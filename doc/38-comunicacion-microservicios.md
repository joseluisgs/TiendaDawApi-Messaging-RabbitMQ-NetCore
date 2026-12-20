# 38. Comunicación entre microservicios

## Índice

- [38.1. Dos canales, cada uno para lo suyo](#381-dos-canales-cada-uno-para-lo-suyo)
- [38.2. REST con Refit: contratos tipados](#382-rest-con-refit-contratos-tipados)
- [38.3. Mapa de dependencias](#383-mapa-de-dependencias)
- [38.4. Rutas internas: solo red interna](#384-rutas-internas-solo-red-interna)
- [38.5. El JWT viaja en cada llamada](#385-el-jwt-viaja-en-cada-llamada)
- [38.6. Mejor esfuerzo: cuando el destinatario no responde](#386-mejor-esfuerzo-cuando-el-destinatario-no-responde)
- [38.7. Qué NO se usa (y por qué)](#387-qué-no-se-usa-y-por-qué)

> En el monolito todo
> hablaba en memoria (llamadas a métodos, eventos de dominio con `MediatR`).
> Repartido en procesos, esa comunicación pasa a ser **red** — y eso cambia las
> reglas del juego.

## 38.1. Dos canales, cada uno para lo suyo

| Canal | Para qué | Ejemplos |
| --- | --- | --- |
| **REST con Refit** | **Toda** la comunicación entre servicios: validaciones, lecturas agregadas, export/import, histórico, emails | orders → catalog (nombre/precio/stock); backup → catalog (importación); graphql → dueños (mutaciones); statistics → backfill de arranque |
| **SignalR** | **Solo hacia el navegador**: tiempo real de negocio | hubs `productos` (en catalog) y `pedidos` (en orders) — el **gateway hace de proxy** |

> **Por qué no SignalR entre servicios**: es transporte de tiempo real para
> clientes, no un canal de llamadas de negocio. La "automatización" interna
> (jobs de fondo) vive **dentro** de cada servicio, no entre ellos.

## 38.2. REST con Refit: contratos tipados

[Refit](https://github.com/reactiveui/refit) genera un **cliente tipado a partir
de una interfaz**: lo que en el monolito era `_catalogRepository.GetByIdAsync()`,
aquí es una llamada HTTP declarada como interfaz C#.

**1 · El contrato** (vive en el servicio **llamante**, no se comparte):

```csharp
// En Orders: contrato con el dueño de los productos
public interface ICatalogApi
{
    [Get("/api/v1/productos/{id}")]
    Task<ProductoSnapshot> GetProductoAsync(long id, CancellationToken ct = default);

    [Post("/internal/productos/{id}/stock/decremento")]
    Task DecrementarStockAsync(long id, DecrementoStockDto dto, CancellationToken ct = default);
}
```

**2 · El registro** (en `Program.cs` o `ServicesConfig` del llamante):

```csharp
services.AddRefitClient<ICatalogApi>()
    .ConfigureHttpClient(c => c.BaseAddress =
        new Uri(configuration["Services:Catalog"] ?? "http://localhost:5105"))
    .AddHttpMessageHandler<AuthorizationForwardingHandler>()  // reenvía el JWT
    .AddTiendaResilience();                                   // ver doc 37
```

**3 · El uso** (parece una llamada local, pero es red):

```csharp
var producto = await catalogApi.GetProductoAsync(id, ct);   // GET → catalog:5105
```

| Aspecto | Decisión |
| --- | --- |
| **Direcciones** | Por configuración (`Services:*`): en Docker el nombre del contenedor, en local `localhost:{puerto}` |
| **Contratos** | Cada servicio declara **sus** interfaces `I*Api` — sin proyecto compartido de contratos (evita acoplamiento) |
| **Resiliencia** | Cada cliente lleva la política de [37](37-resiliencia-polly.md) (`.AddTiendaResilience()`) |
| **Auth** | El llamante **reenvía el JWT** del usuario original (nunca inventa identidad) |

## 38.3. Mapa de dependencias

```mermaid
flowchart LR
    ORD["orders"] -->|"nombre / precio / stock<br/>y descuento atómico"| CAT["catalog"]
    ORD -->|"valida usuario"| ID["identity"]
    ORD -.->|"5 avisos de pedido · **bus**"| MAIL["email"]
    BKP["backup"] -->|"export lee · import escribe<br/>vía el dueño"| CAT
    GQL["graphql"] --> CAT
    GQL --> ID
    GQL --> ORD
    GQL --> HIST["historical"]
    CAT -->|"serie de precios · feed de vistas (Refit)"| HIST
    CAT -.->|"puntos de precio · **bus**"| HIST
    CAT -.->|"producto creado · reporte · **bus**"| MAIL
    CAT -->|"guarda imagen (Refit)"| STO["storage"]
    CAT -.->|"borra imagen · **bus**"| STO
    ID -->|"me/feed"| HIST
    ID -.->|"email de bienvenida · **bus**"| MAIL
    HIST -.->|"puntos de precio · **bus**"| EST["statistics"]

    style CAT fill:#e67e22,color:#fff
    style ORD fill:#9b59b6,color:#fff
    style ID fill:#16a085,color:#fff
    style MAIL fill:#f1c40f,color:#000
```

**Lectura**: `catalog` es el nodo más consultado (es el dueño del catálogo);
`graphql` y `statistics` son **agregadores**: leen sus **propias copias** (Fase
B) y ya no hacen lecturas REST en runtime — `graphql` solo llama a los dueños
para **mutar** y `statistics` usa sus clients Refit **únicamente en el
backfill** de arranque (4 flechas que este mapa ya no dibuja). `email` y
`historical` son **hojas**: nadie depende de ellos para una respuesta.

**Los trazos discontinuos son el bus** (RabbitMQ + MassTransit): los avisos
—bienvenida, pedido, producto, borrado de imagen y puntos de precio— **no son
llamadas**, son hechos publicados en una cola. La línea continua es REST con
Refit (ver más abajo y [39](39-mensajeria-rabbitmq-masstransit.md)). Un mismo
par de servicios puede usar los dos canales para cosas distintas: `catalog` le
*pide* la serie a `historical` por REST y le *publica* un punto de precio por
el bus, porque son operaciones con requisitos opuestos (respuesta vs. aviso).

**Regla de dependencias**: los grafos **no tienen ciclos de negocio** — un
servicio no depende de otro que dependa de él en la misma operación (los ciclos
que sí existen, como orders→catalog→historical, son de lectura secundaria).

## 38.4. Rutas internas: solo red interna

Las operaciones **entre servicios** usan prefijos `/internal/*` que **no se
publican en el gateway** (ver [36](36-api-gateway-yarp.md)):

| Método | Ruta | Consumidor | Acción |
| --- | --- | --- | --- |
| GET | `/internal/users/{id}` (identity) | orders | Existe y no está borrado (404 → pedido rechazado) |
| GET | `/internal/users/activos` (identity) | catalog, **statistics** | Usuarios activos (reporte semanal y backfill, B4b) |
| GET | `/internal/pedidos` (orders) | **graphql, statistics** | Instantánea de pedidos para el backfill de sus proyecciones (B2/B4b) |
| GET | `/internal/proveedores` (catalog) | **statistics, backup** | Snapshot de proveedores sin JWT; con `?isDeleted=true` devuelve también los borrados (B3/B4) |
| POST | `/internal/productos/{id}/stock/decremento` (catalog) | orders | Descuento atómico con validación: `204` ok · `404` · `422` stock insuficiente |
| POST | `/api/catalog/internal/{productos,categorias,proveedores}/import` (catalog) | backup | Upsert por clave con IDs explícitos |
| POST | `/internal/storage/files` (storage) | catalog | Guarda imágenes (el **borrado** ya no es HTTP: va por el bus) |
| GET · POST | `/internal/historial/*` (historical) | catalog, identity | Serie de precios, feed y escritura del dual-write |

> 🎓 **Por qué tantas rutas de instantánea** (pedidos, proveedores, usuarios):
> la Fase B (§[39.13](39-mensajeria-rabbitmq-masstransit.md)) hace que cada
> agregador arranque con su copia VACÍA y la rellene con una instantánea por
> REST — sin JWT, porque en el arranque no hay petición de la que reenviarlo
> (hallazgo medido en B3).

> 🎓 **Cambio respecto al monolito**: dos rutas de la tabla original **ya no
> existen** porque su operación viaja por el bus en vez de por Refit —
> `POST /internal/emails` (los avisos → cola `enviar-email`) y el
> `DELETE /internal/storage/files` (borrado de imagen → cola `borrar-archivo`).
> El `POST` de storage **se queda**: subir un fichero sí necesita la respuesta,
> porque el `orders`/`catalog` tiene que guardar la URL que storage devuelve.
> Regla aplicada para decidirlo: *si hace falta la respuesta → REST; si solo
> hace falta que pase algo → bus* (ver
> [39](39-mensajeria-rabbitmq-masstransit.md)).

**Por qué prefijos distintos** (`/internal/…` y `/api/catalog/internal/…`):
cada servicio es dueño de su espacio de rutas; el prefijo largo de catalog
(`/api/catalog/internal/…`) convive con sus rutas públicas (`/api/v1/…`) sin
colisionar.

> 🎓 **Regla de seguridad (R7)**: aunque una ruta interna estuviera mal
> configurada en el gateway, **no existe ninguna fila** que la enrute → el
> endpoint es inalcanzable desde el exterior. Solo la red Docker lo resuelve.

## 38.5. El JWT viaja en cada llamada

El usuario autentica **una vez** contra el gateway, pero los servicios internos
necesitan saber **quién** pide qué (por ejemplo, `GET /api/v1/pedidos` exige
ADMIN):

```mermaid
sequenceDiagram
    participant C as Cliente
    participant G as Gateway
    participant S as statistics
    participant U as identity/catalog/orders

    C->>G: GET /api/v1/estadisticas/resumen (Bearer del admin)
    G->>S: proxy (valida en el borde)
    S->>U: GET /api/v1/users (Refit) con EL MISMO Bearer
    U->>U: valida el token (doble validación)
    U-->>S: 200 (el rol ADMIN pasa)
    S-->>C: 200 con la vista agregada
```

- El cliente de Refit lleva `AuthorizationForwardingHandler`: **copia** la
  cabecera del request entrante al llamado — jamás fabrica un token.
- Si el llamante es **anónimo** (sin cabecera), la llamada interna sale sin
  token: los endpoints internos que no requieren auth la aceptan.

## 38.6. Mejor esfuerzo: cuando el destinatario no responde

No todo fallo puede frenar la operación principal. Criterio: **la respuesta al
usuario no depende de un servicio secundario**.

| Operación | Si el destinatario cae |
| --- | --- |
| **Aviso de email** (publicado en el bus) | El mensaje se escribe en el **outbox** dentro de la MISMA transacción que el negocio: el pedido/registro/producto se crea igual **y** el aviso no se pierde (espera en la cola a que `email` vuelva) — ver [39](39-mensajeria-rabbitmq-masstransit.md) |
| **Validación de usuario / stock** | **Sí** se propaga el error: sin verificar, no se crea el pedido (fail-closed) |
| **Histórico / feed** | Lectura complementaria: si `historical` cae, la vista de histórico falla pero el producto se sirve |

**El ejemplo del email en pedidos**: al crear un pedido se publican dos avisos
(admin y cliente). Si `email` está caído en ese instante:

```
[13:04:47 INF] PedidoCreadoEmailHandler: publicado en el outbox (fila persistida)
[13:04:56 INF] HTTP POST /api/v1/pedidos/me responded 201   ← el pedido SALE
   ... email-service caído durante 3 minutos ...
[13:07:41 INF] [EMAIL] Encolado desde el bus: Pedido #... confirmado → cliente
[13:07:41 INF] [EMAIL] Encolado desde el bus: Nuevo Pedido #... → admin@tienda.com
```

**Ya no hay línea de `WRN ... no se encoló el aviso`**: antes, la resiliencia
([37](37-resiliencia-polly.md)) reintentaba la llamada y, si se agotaba, el
aviso se perdía en silencio. Ahora la cola retiene el mensaje y **la entrega
espera a que el servicio vuelva** — es la diferencia entre *reintentar* y *no
perder*.

## 38.7. Qué NO se usa (y por qué)

> 🎓 **Nota de evolución**: en la variante base (monolito/CQRS/micro) aquí
> decía *"colas de mensajes: fuera de alcance didáctico"*. **Esa frase ya no
> aplica**: este repositorio añade RabbitMQ + MassTransit con outbox
> transaccional para los avisos. Ver
> [39 · Mensajería con RabbitMQ y MassTransit](39-mensajeria-rabbitmq-masstransit.md).

| Tecnología | Por qué no está |
| --- | --- |
| **gRPC** | REST con Refit unifica el transporte **síncrono**: un solo estilo de llamada para todo el proyecto |
| **Kafka / event streaming** | Para *avisar* basta una cola con un consumidor; el streaming con replay y particiones es un tema posterior |
| **Sagas** | Los commands son atómicos (transacción única, ver [39](39-mensajeria-rabbitmq-masstransit.md)): no hay proceso multi-paso que compense |
| **Eventos de dominio entre servicios** | Los domain events de MediatR siguen existiendo, pero **dentro** de un servicio (p.ej. catalog: PostgreSQL → read model). Entre servicios los hechos viajan **publicados en el bus** (bienvenida, pedido, borrado, precio) |
| **Headers `X-User-Id`** | La identidad viaja en el **propio `Authorization: Bearer`**: mismo token, mismo significado, sin identidad falsificable |

**La contrapartida asumida** se reparte ahora por canales:

- **Síncrono (REST + [37](37-resiliencia-polly.md))**: si el servicio que
  *necesitas* para responder está caído, la operación falla o se degrada — por
  eso la resiliencia no es opcional.
- **Asíncrono (bus)**: el emisor **no espera** a nadie; el riesgo se traslada a
  *retraso* en la entrega, nunca a pérdida (outbox). Ese es el intercambio que
  hace esta variante: un poco más de infraestructura a cambio de que los
  avisos dejen de depender del ánimo de la red.

---

**Ver también**: [35 · Arquitectura de microservicios](35-arquitectura-microservicios.md) ·
[36 · API Gateway (YARP)](36-api-gateway-yarp.md) ·
[37 · Resiliencia (Polly)](37-resiliencia-polly.md) ·
[39 · Mensajería con RabbitMQ y MassTransit](39-mensajeria-rabbitmq-masstransit.md)
