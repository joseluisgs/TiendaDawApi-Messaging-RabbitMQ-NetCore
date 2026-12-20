# 39. Mensajería con RabbitMQ y MassTransit

## Índice

- [39.1. El problema: REST no sirve para avisos](#391-el-problema-rest-no-sirve-para-avisos)
- [39.2. El mapa de publicadores y consumidores](#392-el-mapa-de-publicadores-y-consumidores)
- [39.3. MassTransit en diez líneas](#393-masstransit-en-diez-líneas)
- [39.4. Los contratos: un único idioma compartido](#394-los-contratos-un-único-idioma-compartido)
- [39.5. La vida de un mensaje: colas, reintentos y dead-letter](#395-la-vida-de-un-mensaje-colas-reintentos-y-dead-letter)
- [39.6. Outbox transaccional: el mensaje NO se pierde](#396-outbox-transaccional-el-mensaje-no-se-pierde)
- [39.7. Transacción única en los tres servicios](#397-transacción-única-en-los-tres-servicios)
- [39.8. MongoDB, réplica set y la trampa de la v8](#398-mongodb-réplica-set-y-la-trampa-de-la-v8)
- [39.9. Cómo se prueba](#399-cómo-se-prueba)
- [39.10. Qué ha cambiado respecto al monolito y a CQRS](#3910-qué-ha-cambiado-respecto-al-monolito-y-a-cqrs)
- [39.11. At-least-once e idempotencia](#3911-at-least-once-e-idempotencia)
- [39.12. Operar el sistema](#3912-operar-el-sistema)
- [39.13. Fase B: proyecciones (leer sin preguntar)](#3913-fase-b-proyecciones-leer-sin-preguntar)

> Este documento es la **segunda parte** de [38 · Comunicación entre
> microservicios](38-comunicacion-microservicios.md): allí se explica el canal
> **síncrono** (REST con Refit, el que manda para *pedir*), y aquí el canal
> **asíncrono** (RabbitMQ + MassTransit, el que manda para *avisar*). Si solo
> vas a leer uno, lee primero 38 — porque casi todo lo de este documento
> existe para responder a una pregunta que allí queda abierta: *¿y si el
> destinatario no está?*

## 39.1. El problema: REST no sirve para avisos

En el monolito, "avisar" era gratis: una llamada a método en memoria y, si
fallaba, un `try/catch` y un `Log.Warning`. Al repartir en microservicios esa
misma llamada pasa a ser **red**, y la red tiene una propiedad nueva y
molesta: **puede estar caída en el momento exacto en que la necesitas**.

El criterio de diseño (el mismo que ya usa [38](38-comunicacion-microservicios.md))
es que **la respuesta al usuario no depende de un servicio secundario**. Pero
`try/catch` sobre una llamada HTTP no cumple ese criterio: solo decide *callar*
el error, no evitar la pérdida.

```mermaid
sequenceDiagram
    participant U as Usuario
    participant O as orders
    participant M as email (caído)

    Note over O,M: ANTES · fire-and-forget por REST
    U->>O: POST /api/v1/pedidos/me
    O->>O: guarda el pedido en Mongo
    O--xM: POST /internal/emails (conexión rechazada)
    O->>O: catch → Log.Warning
    O-->>U: 201 Created
    Note over M: ❌ El aviso NO existe en ningún sitio.<br/>No hay cola, no hay reintento, no hay rastro.
```

El pedido se crea (bien), pero el aviso **se pierde para siempre**: no hay
cola que lo retenga mientras el receptor vuelve, ni forma de enterarte de que
faltó. Y peor: como el fallo está *silenciado*, el día que dejes de mandar
emails ni te enteras.

> 🎓 **Por qué no basta con reintentar en el llamante**: reintentar desde
> `orders` obliga a `orders` a vivir con el ciclo de vida de `email` (cuánto
> tarda, cuántos reintentos, qué pasa si se cae a mitad). Eso es **acoplamiento
> temporal**: el emisor y el receptor dejan de poder desplegarse, escalarse y
> fallar por separado. La cola rompe ese acoplamiento porque **el estado del
> mensaje pasa a vivir en un sitio que no es de nadie de los dos**.

La solución es cambiar el verbo: en vez de *decirle* a `email` que mande un
email, se **publica un hecho** en una cola y `email` lo recoge cuando pueda.

```mermaid
sequenceDiagram
    participant U as Usuario
    participant O as orders
    participant B as RabbitMQ
    participant M as email

    Note over O,M: DESPUÉS · hecho publicado en el bus
    U->>O: POST /api/v1/pedidos/me
    O->>O: guarda el pedido + escribe la fila del outbox<br/>EN LA MISMA transacción
    O-->>B: (el delivery service enviará la fila)
    O-->>U: 201 Created
    Note over B: El mensaje ESPERA en la cola<br/>aunque email esté caído
    M->>B: consume cuando vuelve
    M->>M: encola en el Channel → SMTP
    Note over M: ✅ Ningún aviso se pierde
```

**La diferencia no es de velocidad, es de quién asume el riesgo**: antes era
`orders` el que se comía el fallo; ahora es la cola la que retiene el mensaje.

## 39.2. El mapa de publicadores y consumidores

Tres mensajes (contratos) recorren el sistema. Cada uno nace donde ocurre el
hecho y termina en el servicio que sabe hacer algo con él:

```mermaid
flowchart LR
    subgraph productores
        ID["identity"]
        CAT["catalog"]
        ORD["orders"]
    end

    subgraph bus["RabbitMQ"]
        Q1["cola enviar-email"]
        Q2["cola borrar-archivo"]
        Q3["cola registrar-precio-historico"]
    end

    subgraph consumidores
        MAIL["email"]
        STO["storage"]
        HIST["historical"]
    end

    ID -->|"email de bienvenida"| Q1
    ORD -->|"2 avisos de pedido"| Q1
    CAT -->|"producto creado · reporte"| Q1
    CAT -->|"borrar imagen de producto"| Q2
    CAT -->|"precio de nacimiento / cambio"| Q3

    Q1 --> MAIL
    Q2 --> STO
    Q3 --> HIST

    style CAT fill:#e67e22,color:#fff
    style ORD fill:#9b59b6,color:#fff
    style ID fill:#16a085,color:#fff
    style MAIL fill:#f1c40f,color:#000
    style STO fill:#3498db,color:#fff
    style HIST fill:#e74c3c,color:#fff
```

**Lectura**: los tres productores son **hojas hacia atrás** — `identity`,
`catalog` y `orders` publican y siguen sin esperar nada; los tres consumidores
son **hojas hacia delante** — nadie los necesita para responder. Esa simetría es
lo que hace que el grafo de [38](38-comunicacion-microservicios.md) no gane
ningún ciclo nuevo.

| Contrato | Publica | Consume | ¿Y si el consumidor cae? |
| --- | --- | --- | --- |
| `EnviarEmail` | identity, catalog, orders | email | El mensaje espera en la cola |
| `BorrarArchivo` | catalog | storage | El mensaje espera; el borrado es **idempotente** |
| `RegistrarPrecioHistorico` | catalog | historical | El mensaje espera; no bloquea el precio |

> **Fase B** (§39.13): la familia `Proyectar*` añade los contratos de
> *event-carried state transfer* (`Proyectar{Producto,Categoria,Proveedor}` y
> `ProyectarPedido`) — publica catalog u orders y consumen graphql, statistics
> y backup, **una cola por servicio** sobre el mismo exchange. El esquema de
> arriba no los dibuja para no ensuciar el mapa de los avisos, pero la regla
> es la misma: el emisor publica sin esperar.

**Qué NO va por el bus** (y por qué): todo lo que es *pedir* — existencia de
usuario, descuento atómico de stock, serie de precios leída en una vista—
sigue en REST con Refit, porque **ahí la respuesta importa**. El bus es para
cosas que el emisor puede hacer *sin mirar* lo que hace el receptor.

> 🎓 **Regla para decidir (la que vale en clase)**: si el emisor necesita la
> respuesta para terminar su trabajo → REST. Si solo necesita que *algún día*
> pase algo → bus. Pregúntate: *¿me importa que llegue en 50 ms?* Si la
> respuesta es no, no es una llamada, es un aviso.

## 39.3. MassTransit en diez líneas

[MassTransit](38-comunicacion-microservicios.md) es la librería que aporta el
"dialecto": configuración del bus, consumidores, reintentos y —lo importante
aquí— el **outbox**. Se registra igual en los 6 servicios que lo usan, con un
único bloque copiable:

```csharp
services.AddTiendaMessaging(cfg => {
    cfg.AddConsumer<EnviarEmailConsumer>();          // quién consume
    cfg.UsingRabbitMq((context, bus) => {
        bus.Host(settings.Uri);                       // dónde está el broker
        bus.ConfigureEndpoints(context);              // colas en kebab-case
    });
});
```

| Pieza | Qué hace | Por qué está así |
| --- | --- | --- |
| `AddTiendaMessaging()` | Envuelve el registro (en `BuildingBlocks/Messaging`) | Configuración **idéntica en los 6 servicios**: una sola fuente de verdad |
| `AddConsumer<T>()` | Declara el consumidor | MassTransit crea la cola y el enlace solo por declararlo |
| `UsingRabbitMq` | Elige el transporte | El mismo código serviría con otro transporte (cambio de 5 líneas) |
| `ConfigureEndpoints` | Crea colas en **kebab-case** | `enviar-email`, `borrar-archivo`… nombres legibles en la UI de Rabbit |
| Retry ×3 con backoff → cola `_error` | Reintenta y luego **no tira el mensaje** | Un mensaje inválido es un *bug del productor*: debe verse, no desaparecer |

**Consumidor = una clase que implementa `IConsumer<T>`**. No hay controller, no
hay ruta, no hay JWT: el mensaje ya llegó autenticado por la red interna del
broker.

```csharp
public sealed class BorrarArchivoConsumer(IStorageService storage, ILogger<...> logger)
    : IConsumer<BorrarArchivo> {
    public async Task Consume(ConsumeContext<BorrarArchivo> ctx) {
        if (string.IsNullOrWhiteSpace(ctx.Message.Url))
            throw new InvalidOperationException("BorrarArchivo sin Url");  // → reintentos → _error
        await storage.DeleteFileAsync(ctx.Message.Url);
    }
}
```

> 🎓 **Por qué el `throw` es correcto y no un `return`**: un mensaje con datos
> corruptos es un fallo del que lo publicó. Si lo "tragas" con un `return`, el
> bug pasa desapercibido. Si lanzas, MassTransit reintenta 3 veces (por si fue
> un fallo transitorio) y después **aparca el mensaje en `_error`** con toda su
> causa: lo ves en la UI del broker, lo reproduces, lo arreglas. Es el mismo
> espíritu que el DLQ de [37](37-resiliencia-polly.md), pero aplicado a datos
> en lugar de a conexiones.

## 39.4. Los contratos: un único idioma compartido

Los mensajes viven en `BuildingBlocks/Messaging/Contracts`, compartidos por
todos los servicios (mismo criterio que los clients Refit de
[38](38-comunicacion-microservicios.md)):

```csharp
public sealed record EnviarEmail(string To, string Subject, string Body, bool IsHtml);
public sealed record BorrarArchivo(string Url);
public sealed record RegistrarPrecioHistorico(long ProductoId, decimal Precio);
```

| Decisión | Por qué |
| --- | --- |
| `record` (no `class`) | Son **hechos**, no entidades: inmutables, con `==` por valor |
| En `BuildingBlocks`, no en cada servicio | El contrato es un **acuerdo**, no propiedad de nadie; si cada uno define el suyo, el bus se llena de traducciones |
| **`decimal`** en `RegistrarPrecioHistorico` | Dinero de punta a punta: en el monolito era `double` y había casts; aquí el dinero es `decimal` en los cuatro repos (el precio que llega a Cassandra es el que se publicó) |
| Sin colecciones de dominio dentro | El mensaje es chico y autodescriptivo: en la cola viaja serializado (JSON) y nadie debería deserializar un agregado entero |

> ⚠️ **Contrato = API pública, con las mismas reglas**: no se puede cambiar un
> campo que ya viaja por la cola (los mensajes viejos siguen ahí dentro de la
> cola cuando despliegues). Se **añade**, no se **renombra**. Esto es
> "versionado de contratos" y es el primer sitio real donde el alumno ve por qué
> un `rename` en un DTO no es un refactor inocente.

## 39.5. La vida de un mensaje: colas, reintentos y dead-letter

```mermaid
flowchart LR
    P["Productor<br/>Publish()"] -->|1| O["Tabla outbox<br/>(BD del productor)"]
    O -->|2| D["Delivery service"]
    D -->|3| X["Exchange de Rabbit"]
    X -->|4| Q["Cola<br/>enviar-email"]
    Q -->|5| C["Consumidor"]
    C -->|"ok"| F["✅ hecho"]
    C -->|"excepción"| R{"¿Quedan reintentos?"}
    R -->|"sí (×3 con backoff)"| Q
    R -->|"no"| E["Cola enviar-email_error<br/>💀 dead-letter"]
```

**Cola vs. tópico**: aquí todo va a **colas** (un mensaje, un consumidor: el
email lo manda *el* servicio de email). Los tópicos (publicación a muchos) se
usarían si hubiera varios suscriptores independientes del mismo hecho; en esta
serie solo hay uno por mensaje, y `ConfigureEndpoints` lo resuelve.

**Por qué la cola `_error` es más importante que el retry**: los reintentos
cubren *fallos transitorios* (un reinicio, una latencia puntual). La cola de
errores cubre lo que los reintentos **no pueden arreglar**: mensajes malos. Sin
ella, un bug del productor se convierte en un silencio — exactamente el
problema que veníamos huyendo del `try/catch`.

## 39.6. Outbox transaccional: el mensaje NO se pierde

Este es el corazón del diseño y la razón por la que este repositorio se llama
*Messaging*. El escenario temible ya no es "el consumidor está caído" (eso lo
resuelve la cola): es **"el broker está caído cuando publico"**.

Si publicar fuera una llamada a Rabbit y guardar el negocio otra operación,
habría dos fallos posibles:

```mermaid
flowchart TB
    A["Guardo el pedido en Mongo"] --> B{"¿Y si el proceso<br/>muere AQUÍ?"}
    B -->|"sí"| C["❌ Negocio guardado<br/>aviso perdido"]
    A --> D["Publico en Rabbit"] --> E{"¿Y si Rabbit<br/>no responde?"}
    E -->|"sí"| C
    style C fill:#e74c3c,color:#fff
```

La ventana existe **sea cual sea el orden**. La solución es no tener dos
operaciones, sino **una**: el mensaje se escribe *dentro de la misma
transacción que el negocio*.

```mermaid
sequenceDiagram
    participant API as API (command)
    participant DB as BD (Mongo/Postgres)
    participant BR as RabbitMQ (CAÍDO)
    participant DS as Delivery service

    API->>DB: BEGIN TRANSACTION
    API->>DB: guarda el pedido
    API->>DB: INSERTA la fila del outbox (mismo commit)
    API->>DB: COMMIT ✅
    Note over DB: Todo persistido AUNQUE Rabbit esté caído
    API-->>API: 201 Created (respuesta rápida)

    Note over DS: Más tarde, Rabbit vuelve
    DS->>DB: lee outbox pendiente
    DS-->>BR: publica el mensaje
    BR-->>DS: OK → se marca como entregado
    Note over DB: outbox.messages = 0 (drenado)
```

| Qué garantiza | Cómo |
| --- | --- |
| **Cero pérdida con el broker caído** | El mensaje se persiste en la BD **antes** de responder, en la misma transacción que el negocio |
| **Cero pérdida si el proceso muere** | La fila está en disco; al arrancar, el delivery service la retoma |
| **At-least-once** | El delivery reintenta hasta confirmar; puede repetir (ver [39.11](#3911-at-least-once-e-idempotencia)) |
| **Sin tocar los repositorios** | El outbox es infraestructura: publicar escribe una fila, `SaveChanges` la confirma |

> 🎓 **Por qué "outbox duro" (decisión D5) y no "outbox con reintentos"**: la
> alternativa barata es publicar y, si falla, reintentar en memoria. Eso deja
> una ventana (proceso muerto entre el negocio y el reintento = mensaje perdido)
> y un estado volátil en RAM. El outbox en BD **no tiene ventana**: o está todo
> commitado o no está nada. En clase es la demostración física de *atomicidad
> distribuida* — y es la misma idea que ya viste con las transacciones de
> [15 · Pedidos y transacciones](15-pedidos-transacciones.md), solo que aquí
> "transacción" cruza el límite entre una BD y un broker.

**Dónde vive cada outbox** (una base de datos por servicio, ver
[35](35-arquitectura-microservicios.md)):

```mermaid
flowchart TB
    subgraph catalog["catalog (PostgreSQL)"]
        T1["catalog_db:<br/>OutboxMessage · OutboxState · InboxState"]
    end
    subgraph identity["identity (PostgreSQL)"]
        T2["identity_db:<br/>OutboxMessage · OutboxState · InboxState"]
    end
    subgraph orders["orders (MongoDB · réplica set rs0)"]
        T3["orders_db:<br/>outbox.messages · outbox.states"]
    end
    T1 --> D1["Delivery service<br/>de catalog"]
    T2 --> D2["Delivery service<br/>de identity"]
    T3 --> D3["Delivery service<br/>de orders"]
    D1 & D2 & D3 --> R["RabbitMQ"]

    style R fill:#f1c40f,color:#000
```

## 39.7. Transacción única en los tres servicios

El outbox solo es atómico si **el commit es único**. En este repositorio eso se
consigue con un *behavior* de MediatR — la misma técnica de pipeline que ya
usáis con CQRS ([14](14-mediatr-cqrs-eventos.md)), aplicada aquí a la
transacción:

```mermaid
sequenceDiagram
    participant C as Controller
    participant B as TransactionBehavior
    participant H as Handler (negocio)
    participant R as Repositorio
    participant N as Notification handlers<br/>(publican)

    C->>B: Send(CreatePedidoCommand)
    B->>B: BeginTransaction()
    B->>H: next()
    H->>R: guarda el pedido (SaveChanges DENTRO)
    H->>N: Publish(PedidoCreadoNotification)
    N->>N: publica en el outbox (misma transacción)
    H-->>B: resultado
    B->>B: COMMIT 🎯
    B-->>C: 201 Created
    Note over B: ¿Alguien lanza? → no hay COMMIT<br/>→ rollback total: "nada ocurrió"
```

| Servicio | Comportamiento | Transacción |
| --- | --- | --- |
| catalog | `TransactionBehavior` sobre `CatalogDbContext` | `BeginTransaction → handler → Commit` |
| identity | `TransactionBehavior` sobre `TiendaDbContext` | igual (IdentityCore comparte el mismo contexto) |
| orders | `TransactionBehavior` sobre el `MongoDbContext` del outbox | `BeginTransaction → handler → CommitTransaction` |

**Qué gana la transacción única** (y por qué se cambió de dos commits a uno):

1. **Cero ventana de pérdida**: no hay instante en el que exista el negocio y
   falte el mensaje.
2. **Un solo concepto que enseñar**: los tres servicios explican lo mismo.
3. **El 500 significa "nada ocurrió"**: si un handler de notificación falla
   (p.ej. Mongo caído), se revierte *todo*; antes devolvías 500 **con el pedido
   ya creado** — un estado raro de explicar.

> ⚠️ **Efecto secundario documentado**: las invalidaciones de caché que hacen
> los handlers pasan unos milisegundos *antes* del commit. Es una ventana
> despreciable y se asume; lo que no se asume es perder mensajes.

> 🎓 **Por qué un behavior y no `try/catch` en cada handler**: la transacción
> es una **política transversal** (como el middleware HTTP de
> [02](02-arquitectura-pipeline-http.md)) — se aplica a *todo* `…Command` sin
> repetirla ni permitir que alguien se la salte. En MediatR, eso es exactamente
> lo que hace un `IPipelineBehavior`: el mismo pipeline que ya usáis para
> validación, ahora para atomicidad.

## 39.8. MongoDB, réplica set y la trampa de la v8

`orders` usa MongoDB, y MongoDB **solo permite transacciones en un clúster
(réplica set)**, no en una instancia suelta. Por eso el compose levanta `rs0`
con un nodo (ver [09 · MongoDB y Cassandra](09-mongodb-cassandra.md)): no es
"por si acaso", es **requisito del outbox**.

La segunda lección es del propio código de MassTransit. En la **v8.5.11**
(pineada en `Directory.Packages.props`; la v9+ es comercial), el contexto
Mongo del outbox **abre la transacción pero no la cierra**: el commit lo tiene
que pedir la aplicación.

```mermaid
flowchart LR
    A["AddSend() en MongoDbScopedBusContext"] --> B["BeginTransaction +<br/>inserta OutboxState"]
    B --> C{"¿Alguien llama<br/>CommitTransaction?"}
    C -->|"no"| D["❌ Dispose aborta la<br/>transacción = PÉRDIDA SILENCIOSA<br/>ni error, ni log, ni fila"]
    C -->|"sí (nuestro code)"| E["✅ Negocio + outbox en<br/>un único commit"]
    style D fill:#e74c3c,color:#fff
    style E fill:#27ae60,color:#fff
```

Ese "❌" se reproduciró **en vivo** durante el desarrollo: siete publicaciones
con el broker caído, cero filas en Mongo y ni un solo error en los logs. Se
detectó mirando el código fuente de la librería, no con un test — y por eso el
patrón final es `BeginTransaction → negocio → publicaciones → CommitTransaction`
(explicitísimo, exactamente como el sample oficial `Sample-Outbox`).

| Versión | Qué pasa |
| --- | --- |
| **8.5.11 (aquí)** | La app debe pedir el commit: `MongoDbContext.CommitTransaction(...)` |
| **9.x** | Existe `ITransactionalOutbox.Commit` — la librería lo hace sola. **No se usa**: es comercial |

## 39.9. Cómo se prueba

Tres niveles, de más rápido a más lento, todos en la solución:

```mermaid
flowchart TB
    U["Nivel 1 · Unit<br/>AddMassTransitTestHarness"] -->|"bus en memoria<br/>milisegundos"| I["Nivel 2 · Integración<br/>contenedor RabbitMQ real"]
    I -->|"cola real<br/>segundos"| E["Nivel 3 · E2E<br/>4 suites contra la pila entera"]
    style U fill:#27ae60,color:#fff
    style I fill:#f39c12,color:#fff
    style E fill:#8e44ad,color:#fff
```

| Nivel | Qué comprueba | Ejemplo |
| --- | --- | --- |
| **Harness** (3 consumidores, 6 tests) | Publicar → consumir → *efecto real* sin broker | `BorrarArchivoConsumer` llama a `DeleteFileAsync(url)` una vez; con `Url` vacío **no** la llama y el mensaje acaba en `_error` |
| **Contenedor RabbitMQ** | El transporte de verdad: host, credenciales, formato de colas | `EnviarEmailRabbitIntegrationTests`: publica por la cola real y verifica el email en el `Channel` |
| **Outbox** | Broker caído → fila persistida → entrega al volver | `BusOutboxIntegrationTests` + la prueba manual con `docker stop tienda-local-rabbitmq` |
| **E2E (4 suites)** | Que nada de lo anterior rompió la API pública | Automation 151 · Newman 145/217 · Bruno local · Bruno Docker |

> 🎓 **El detalle didáctico del harness**: el test harness registra también los
> consumos **fallidos** (`ConsumeFault`), por eso los tests negativos no cuelgan
> esperando un `Any<T>()` que nunca llegaría — y por eso se puede asertar
> *"el mensaje malo llegó, y no se tocó el storage"*.

**La prueba de recuperación** es la que conviene hacer en clase (corta, visual,
inolvidable):

```bash
docker stop tienda-local-rabbitmq      # caemos el broker
# → crear producto (catalog), usuario (identity), pedido (orders)
# → SELECT count(*) FROM "OutboxMessage" → 2 y 1 · outbox.messages → 2
docker start tienda-local-rabbitmq      # lo devolvemos
# → 4 emails en el log + histórico registrado
# → outbox drenado a 0 en los tres servicios
```

## 39.10. Qué ha cambiado respecto al monolito y a CQRS

El sistema es **más complejo** que el monolito, y conviene decir *por qué
compensa* esa complejidad en vez de presentarla como progreso automático.

```mermaid
flowchart LR
    subgraph mono["Monolito / CQRS"]
        A1["Handler MediatR"] -->|"| método"| A2["Servicio"]
        A2 --> A3["BD"]
        A4["Aviso"] -.->|"| método + try/catch"| A2
    end

    subgraph micro["Messaging (aquí)"]
        B1["Handler MediatR"] --> B2["BD + outbox"]
        B1 --> B3["Publica un hecho"]
        B3 -.->|cola| B4["Otro proceso"]
        B5["Delivery service"] -->|"retoma si hace falta"| B2
    end
```

| Eje | Monolito / CQRS | Messaging (este repo) | ¿Por qué cambió? |
| --- | --- | --- | --- |
| **Llamada** | Método en memoria | Mensaje serializado en una cola | El receptor vive en **otro proceso** |
| **Si el receptor cae** | `try/catch` → aviso perdido | La cola retiene el mensaje | La red ahora *puede* estar caída |
| **Atomicidad** | Una transacción de BD | Transacción BD **+** outbox | El mensaje *también* es estado que se debe persistir |
| **Orden** | Llamada en línea | En cola, at-least-once | Aparecen la **idempotencia** y el "¿y si llega dos veces?" |
| **Fallo visible** | Log del emisor | Cola `_error` | El bug lo ve quien lo arregla (el productor) |
| **Despliegue** | Todo junto | Receptor fuera de servicio sin parar al emisor | Desacoplamiento **temporal** |

**Cuándo NO usar un bus** (lo contrario también se enseña): cualquier cosa que
el usuario *espere* — login, lectura de un pedido, descuento de stock con
respuesta— sigue en REST, porque un mensaje en cola **no contesta**. Confundir
ambos casos es el error clásico de arquitectura: *eventual consistency* ahí
donde hacía falta *consistencia inmediata*.

Ver también: [35 · Arquitectura de microservicios](35-arquitectura-microservicios.md) ·
[38 · Comunicación entre microservicios](38-comunicacion-microservicios.md) ·
[14 · MediatR, CQRS y eventos](14-mediatr-cqrs-eventos.md) ·
[12 · CQRS: commands y queries](12-cqrs-commands-queries.md)

## 39.11. At-least-once e idempotencia

El contrato del bus es **at-least-once**: el mensaje se entrega *al menos una
vez*, pero puede repetirse (un crash entre "enviado" y "marcado como
entregado" obliga a reenviar). La consecuencia directa es que **el consumidor
debe poder tratar un duplicado sin romper**:

| Consumidor | ¿Es seguro con duplicados? | Por qué |
| --- | --- | --- |
| `EnviarEmailConsumer` | ✅ Sí (desde **D11**) | **Inbox de MassTransit** en `email`: dedup por `MessageId` antes de llegar al consumidor |
| `BorrarArchivoConsumer` | ✅ Sí | El borrado es **idempotente**: borrar dos veces = borrar una |
| `RegistrarPrecioHistoricoConsumer` | ✅ Sí | Reescribir el mismo punto de precio de la serie es inocuo |

Las tablas `InboxState` / `OutboxState` existen en `catalog_db` e `identity_db`
(outbox de los publicadores), pero **eso no deduplica nada por sí solo**: el
inbox lo usa el servicio **consumidor** cuando procesa un mensaje. Desde D11:

| Consumidor | Infraestructura | ¿Inbox? |
| --- | --- | --- |
| `email` | `Channel` + SMTP + **SQLite** (`email-inbox.db`, solo las tablas del inbox) | ✅ **Sí (D11)** |
| `storage` | sistema de ficheros (sin BD) | ❌ — y no hace falta: es idempotente |
| `historical` | Cassandra (MassTransit no tiene inbox para Cassandra) | ❌ — y no hace falta: es idempotente |

> 🎓 **Por qué SQLite y no otra cosa**: el inbox necesita transacciones y fila
> a fila; MassTransit trae `SqliteLockStatementProvider` (`UseSqlite()`) y
> SQLite no exige ningún contenedor nuevo — un fichero con las 3 tablas del
> outbox/inbox. La ventana de deduplicación es configurable
> (`DuplicateDetectionWindow`) y las filas caducan (cleanup service).

### 39.11.1. Medición: qué pasa con un duplicado

Tres tests automatizados miden el comportamiento real (no una suposición):

```mermaid
flowchart LR
    A["Mismo MessageId<br/>publicado ×2"] --> B{"¿Hay inbox en<br/>el endpoint?"}
    B -->|"no (bus sin inbox)"| C["❌ 2 procesamientos<br/>2 emails al usuario"]
    B -->|"sí (D11: servicio real)"| D["✅ 1 procesamiento<br/>dedup por MessageId"]
    style C fill:#e74c3c,color:#fff
    style D fill:#27ae60,color:#fff
```

| Test | Transporte | ¿Inbox? | Resultado |
| --- | --- | --- | --- |
| `EnviarEmailDuplicadosTests.Publicar_el_mismoMensajeDosVeces_…` | bus en memoria | no | **2 procesamientos** |
| `EnviarEmailRabbitIntegrationTests.Publicar_elMismoMensajeDosVeces_…` | **RabbitMQ real** | no | **2 procesamientos** |
| `EmailInboxDuplicadosIntegrationTests.Publicar_elMismoMensajeDosVeces_ConInbox_…` | **RabbitMQ real** | **✅ sí** | **1 procesamiento** + fila en `InboxState` |

**Conclusión (D11 resuelto)**: el contrato sigue siendo **at-least-once** —
el broker puede entregar dos veces — pero desde D11 `email` **deduplica por
`MessageId` en su inbox**: el duplicado se descarta ANTES del consumidor y el
usuario recibe **un** email. Los dos primeros tests se quedan a propósito
(miden SIN inbox: documentan qué pasaría sin la protección) y el tercero
prueba el cableado real (`AddEntityFrameworkOutbox` + callback de endpoint con
`UseEntityFrameworkOutbox`).

> 🎓 **Qué costó deduplicar** (y por qué antes no estaba):
> 1. **Inbox de MassTransit** en `email`: una mini-BD SQLite con las tablas
>    `InboxState`/`OutboxState`/`OutboxMessage`, `AddEntityFrameworkOutbox`
>    en el bus y el callback `UseEntityFrameworkOutbox` **en el endpoint del
>    consumidor** — sin ese callback las tablas existen pero no deduplican
>    (firma confirmada en MassTransit 8.5.11: `AddConsumer<T>().Endpoint(…)`).
> 2. ~~**Dedup por `MessageId` en la aplicación**~~ (en memoria: pierde estado
>    al reiniciar) — descartado a favor del oficial.
> 3. ~~**Aceptar el duplicado**~~ — era la **D11** original; quedó resuelta
>    en esta fase (el correo repetido es molesto y ahora es evitable).

> 🎓 **Idempotencia = diseño, no suerte**: fíjate que la tabla de "qué ya vi"
> es de la misma familia que la de "qué aún no he enviado". Mismo patrón, dos
> direcciones — y solo funciona en el lado que tiene base de datos.

## 39.12. Operar el sistema

| Qué | Cómo |
| --- | --- |
| Ver colas y mensajes | UI de Rabbit en `http://localhost:15672` (solo 127.0.0.1) |
| Ver que hay algo pendiente | Pestaña *Queues* → `enviar-email` con mensajes > 0 |
| Ver un mensaje fallido | Cola `enviar-email_error` → *Get messages* → causa completa |
| Ver la entrega | Logs de los servicios en `Temp\tienda-logs\*` (`Encolado desde el bus`, `Borrado desde el bus`, `Precio registrado desde el bus`) |
| Ver el outbox | `SELECT count(*) FROM "OutboxMessage"` en `catalog_db`/`identity_db`; `outbox.messages` en `orders_db` |
| Levantar todo | `.\Start-Api.ps1` (infra + 9 servicios + gateway) |
| Parar todo | `.\Start-Api.ps1 -Parar` |

**Señales de que va bien**: colas a 0, outbox a 0, y los tres logs de
consumidores avanzando después de cada operación. Señal de que algo va mal:
cola con mensajes creciendo y consumidor en silencio → mira la cola `_error`.

## 39.13. Fase B: proyecciones (leer sin preguntar)

Hasta aquí el bus servía para **avisar** (emails, borrados, precios) mientras las
lecturas seguían yendo a REST: `statistics`, `backup` y `graphql` **agregaban
llamando a los dueños** en cada query. La Fase B invierte esa regla para las
lecturas: cada agregador mantiene **su propia copia** y la mantiene viva con
eventos — *event-carried state transfer*.

```mermaid
flowchart LR
    subgraph due["Dueño del dato"]
        CAT["catalog<br/>PostgreSQL (fuente de verdad)"]
    end

    CAT -->|"1 · el comando publica<br/>el estado COMPLETO"| OX["outbox de catalog"]
    OX --> B["RabbitMQ"]

    subgraph bff["Agregador"]
        GL["graphql"]
        DB[("graphql_db<br/>productos_proyeccion")]
        GL --> DB
    end

    B -->|"2 · upsert por Id"| DB

    F["3 · al arrancar, si la copia<br/>está vacía → instantánea por REST<br/>(backfill, una sola vez)"] -.-> DB

    style CAT fill:#e67e22,color:#fff
    style DB fill:#27ae60,color:#fff
```

*La figura muestra el primer agregador (graphql, B1); la familia creció hasta
tres: statistics (B3, con pedidos y usuarios en B4b y precios en §39.13.6) y
backup (B4) reciben los mismos eventos en sus PROPIAS colas — ver §39.13.3,
§39.13.4, §39.13.5 y §39.13.6.*

| Pieza | Dónde vive | Qué hace |
| --- | --- | --- |
| `Proyectar{Producto,Categoria,Proveedor}` | `BuildingBlocks/Messaging/Contracts` | Estado completo de la entidad (incluye `IsDeleted` y los nombres desnormalizados) |
| `CatalogoProyeccion` | catalog · **11 puntos de publicación** | Fábrica única: **1 línea** por command |
| `TransactionBehavior` (catalog) | catalog · **antes del `Commit`** | `SaveChangesAsync` → persiste lo publicado |
| `CatalogoProyeccionConsumer` | graphql | `upsert` por clave en `graphql_db` |
| `ProyeccionInitializerExtensions` | graphql · arranque | `EnsureCreated` + **instantánea** si la copia está vacía |
| `ProyeccionRepository` | graphql · queries | Orden `OrderBy(Nombre)` idéntico al REST que sustituye |

### 39.13.1. El bug que enseña el patrón: publicar ≠ persistir

La primera versión de B1 publicó `ProyectarProducto` **después** del último
`SaveChanges` del handler. Resultado, medido en vivo:

```mermaid
sequenceDiagram
    participant C as catalog
    participant DB as PostgreSQL
    participant G as graphql

    C->>C: guardar el producto (SaveChanges)
    C->>C: publicar ProyectarProducto<br/>(solo al change tracker ❌)
    C-->>DB: COMMIT (la fila del outbox NO existe)
    Note over G: la copia se queda congelada:<br/>precio antiguo para siempre
```

**Dos síntomas** que delataron el fallo (los dos medidos, no supuestos): la
proyección de GraphQL devolvía el precio de la semilla, y la cadena del precio
pasó de **~140 ms a ~1100 ms**. La corrección es **un `SaveChanges` antes del
`Commit`**, en un solo sitio:

```csharp
TResponse respuesta = await next();
await dbContext.SaveChangesAsync(cancellationToken);   // ← el outbox vive aquí
await transaction.CommitAsync(cancellationToken);
```

> 🎓 **La regla que hay que llevarse**: en el outbox, **publicar solo mete una
> fila en memoria; quien la fija es el `SaveChanges`**. Si tu publicación ocurre
> *después* del último guardado del handler, el mensaje se pierde **sin ningún
> error**: ni log, ni excepción, ni cola. Por eso el guardado vive en el
> behavior (un único punto) y no repartido por los commands.
>
> 🎓 Y una segunda, igual de útil: **la latencia del outbox se mide, no se
> adivina**. Antes de culpar a un cambio nuevo, se mide la línea base (aquí:
> `git stash` + medición → 131-160 ms *sin* B1, 140 ms *con* B1: idéntico).

### 39.13.2. B2: pedidos en GraphQL y dos reglas nuevas

Con B2 el agregador queda **completo**: productos, categorías *y* pedidos salen
de `graphql_db`. Aparecen dos problemas que no existían en B1 y que se llevan
dos reglas:

**1 · Empujar en el arranque pierde el mensaje.** La primera versión hizo que
la semilla de orders publicara sus pedidos… pero orders arrancaba **antes** que
graphql, y entonces la cola `pedidos-proyeccion` **aún no existía**:

```mermaid
sequenceDiagram
    participant O as orders (6º en arrancar)
    participant R as RabbitMQ
    participant G as graphql (9º)

    O->>R: publica 3 pedidos de la semilla
    R--xR: exchange SIN binding → mensaje descartado
    Note over G: al arrancar, su cola aparece<br/>pero ya no llega nada
    Note over O,G: medido: 7 pedidos en orders<br/>y 4 en la proyección
```

> 🎓 **Regla**: un evento solo existe si hay **alguien declarado para
> recibirlo**. En el arranque eso no se puede garantizar, así que lo que se hace
> es lo mismo que con el catálogo: la proyección **tira** (pull) una
> instantánea por la ruta interna `GET /internal/pedidos` — sin JWT, sin salir
> de la red interna. El orden de arranque deja de importar.

**2 · Una proyección necesita el orden, no el rendimiento.** MassTransit entrega
**en paralelo** por defecto. Con dos eventos del mismo pedido (alta + borrado)
procesándose a la vez:

```
R-RETRY rabbitmq://localhost/pedidos-proyeccion
DbUpdateException → duplicate key value violates PK_pedidos_proyeccion
```

…y, lo peor, al reintentarse el evento **más viejo acaba pisando al más nuevo**:
un pedido quedaba `IsDeleted = true` en orders y `false` en la proyección.

> 🎓 **Regla**: las proyecciones se procesan **en serie**
> (`ConcurrentMessageLimit = 1` en el consumer). Para un espejo, el orden del
> emisor manda sobre el rendimiento; el paralelismo se gana entre entidades
> distintas, nunca dentro de una.

| | B1 (catálogo) | B2 (pedidos) |
| --- | --- | --- |
| Origen de la instantánea | REST de catalog (`/api/v1/productos`) | Ruta interna de orders (`/internal/pedidos`) |
| Concurrencia del consumer | `ConcurrentMessageLimit = 1` (añadido en B2) | `ConcurrentMessageLimit = 1` |
| Orden en la copia | `OrderBy(Nombre)` (como el REST) | `OrderByDescending(CreatedAt)` (como el REST) |
| Clave | `long` espejo (`ValueGeneratedNever`) | `string` (ObjectId de Mongo) |

### 39.13.3. B3: statistics proyecta su catálogo

`statistics` era, con `backup`, uno de los agregadores **sin base de datos** (R5):
en **cada** vista recorría por Refit los tres listados paginados de catalog
(productos, categorías y proveedores, páginas de 100), pedía aparte el contador
de borrados y volvía a recorrer el listado para saber si un producto existía.
B3 le da su propia copia — `statistics_db` — y esas cuatro lecturas pasan a ser
consultas locales:

```mermaid
flowchart LR
    subgraph cat["catalog · dueño del dato"]
        CMD["commands + outbox<br/>(11 publicaciones)"]
    end

    CMD --> B["RabbitMQ<br/>exchange fanout"]

    subgraph gl["graphql"]
        Q1["cola<br/>catalogo-proyeccion"]
        C1["Catalogo<br/>ProyeccionConsumer"]
        DB1[("graphql_db<br/>(sirve TODO<br/>en sus queries)")]
        Q1 --> C1 --> DB1
    end

    subgraph st["statistics"]
        Q2["cola<br/>estadisticas-proyeccion"]
        C2["Estadisticas<br/>ProyeccionConsumer"]
        DB2[("statistics_db<br/>(solo los campos<br/>que calcula)")]
        Q2 --> C2 --> DB2
    end

    B -->|"copia 1"| Q1
    B -->|"copia 2"| Q2

    style B fill:#e67e22,color:#fff
    style DB1 fill:#27ae60,color:#fff
    style DB2 fill:#27ae60,color:#fff
```

**Un evento, dos colas.** El exchange es un *fanout*: entrega **una copia del
mensaje a cada cola binding**. Por eso graphql y statistics reciben el mismo
`ProyectarProducto` sin estorbarse. 🎓 Ojo con el nombre de la cola: por
convención kebab-case, la cola toma el nombre de la clase del consumidor
(`EstadisticasProyeccionConsumer` → `estadisticas-proyeccion`). Si ambos
servicios registraran una clase **con el mismo nombre**, compartirían cola y
**competirían**: cada proyección recibiría a medias los eventos. Cola distinta
= espejo independiente.

| Pieza | Dónde vive | Qué hace |
| --- | --- | --- |
| `EstadisticasProyeccionConsumer` | statistics · bus | `upsert` por clave de los 3 tipos de evento en `statistics_db` |
| `ProyeccionDbContext` | statistics · `Data/` | Tablas `productos/categorias/proveedores_proyeccion` (claves espejo) |
| `ProyeccionInitializerExtensions` | statistics · arranque | `EnsureCreated` + instantánea por REST si la copia está vacía |
| `ProveedoresInternalController` | catalog · `GET /internal/proveedores` | Snapshot sin JWT para el backfill (R7, ver el hallazgo abajo) |
| `IProyeccionRepository` / `ProyeccionRepository` | statistics · lectura | Devuelve **modelos de dominio** (el `EstadisticasCalculator` no cambia) |

**Cada servicio proyecta LO QUE CONSULTA.** GraphQL *sirve* los campos en sus
queries, así que su copia de productos es completa (nombre, descripción,
imagen…). Statistics solo **cruza** números: precio, stock, categoría,
proveedor, borrado y fechas. La misma cola de eventos llena dos tablas con
formas distintas — el contrato es uno, el espejo de cada servicio refleja lo
que ese servicio lee.

**El backfill, la lección de B2 otra vez.** En el arranque local catalog siembra
sus datos de serie (5º en el orden) y `statistics` arranca después (8º): los
mensajes de la siembra se publican con la cola de statistics **aún inexistente**
→ RabbitMQ los descarta. Así que la copia se rellena **tirando** (pull) de una
instantánea por REST —incluidos los **borrados**, que el listado público no
devuelve y que antes se pedían solo por su contador— y a partir de ahí solo
llegan eventos. Importar activos y borrados por separado con una guarda de ids
evita el choque si un producto se borra justo entre las dos pasadas.

**Y un tercer hallazgo, esta vez de autorización.** Productos y categorías se
importaron bien (son endpoints públicos), pero los proveedores llegaron con
`401`: `ProveedoresController` es el **único de los tres con
`[Authorize(Roles = ADMIN)]` a nivel de controlador — los proveedores son datos
de gestión. En el arranque no hay petición entrante de la que reenviar el JWT,
así que la copia de statistics quedaba **sin los proveedores de la semilla**
(solo los que traían los eventos en vivo). Medido, no supuesto:

```mermaid
sequenceDiagram
    participant S as statistics (arranque)
    participant C as catalog

    S->>C: GET /api/v1/proveedores (sin JWT)
    C-->>S: 401 Unauthorized
    Note over S: la instantánea se corta:<br/>la copia queda incompleta
    S->>C: GET /internal/proveedores (R7, red interna)
    C-->>S: 200 con el listado completo
    Note over S: ✅ mismos datos que antes<br/>daba el listado público
```

> 🎓 **Regla**: una instantánea no puede depender de tener un JWT — en el
> arranque no existe el contexto de una petición. Lo que hace falta es una
> **ruta interna** (`/internal/*`, R7): sin token, sin ruta en el gateway, solo
> accesible por la red interna. Es el mismo patrón que la ruta de pedidos que
> añadió orders en B2.

**Qué NO cambia:** el `EstadisticasCalculator` ni una línea — el repositorio
convierte cada fila en los **mismos modelos de dominio** que devolvía el mapeo
de snapshots, así que los números de las 9 vistas salen idénticos. Siguen por
Refit los **pedidos** (orders), los **usuarios** (identity: aún no publica
eventos) y el **histórico de precios** (historical): cada uno será su slice.

### 39.13.4. B4: backup exporta desde su copia

`backup` era el último agregador sin BD (R5) y su caso de uso era el más
curioso: **el export recorría por Refit las rutas públicas de catalog en cada
descarga** — tres entidades paginadas de 100 en 100, ×2 si se pedían
`incluirBorrados`, reenviando el JWT del llamante porque los proveedores exigen
ADMIN. B4 le da `backup_db` y esa lectura pasa a ser local:

```mermaid
flowchart LR
    subgraph cat["catalog · dueño del dato"]
        CMD["commands + outbox<br/>(11 publicaciones)"]
        IMP["rutas internas<br/>/internal/* (import)"]
    end

    CMD --> B["RabbitMQ<br/>exchange fanout"]

    subgraph servicios["Agregadores (una cola cada uno)"]
        Q1["catalogo-proyeccion"]
        Q2["estadisticas-proyeccion"]
        Q3["backup-proyeccion"]
    end

    B --> Q1
    B --> Q2
    B --> Q3

    subgraph bkp["backup"]
        C3["Backup<br/>ProyeccionConsumer"]
        DB3[("backup_db<br/>copia COMPLETA")]
        EXP["export → zip/json/csv"]
        Q3 --> C3 --> DB3 --> EXP
    end

    EXP -.->|"❌ antes: 6+ llamadas<br/>paginadas por descarga"| CAT2["rutas públicas<br/>de catalog"]

    IMP -->|"✅ el import sigue aquí:<br/>el dueño valida y hace el upsert"| CAT2

    style B fill:#e67e22,color:#fff
    style DB3 fill:#27ae60,color:#fff
    style IMP fill:#8e44ad,color:#fff
```

**Leer sin preguntar; escribir solo donde el dueño.** Esa es la regla completa
de la Fase B aplicada a un servicio que hace las dos cosas: el **export**
(una lectura) sale de su copia; el **import** (una escritura) sigue yendo a los
endpoints internos de catalog — allí viven el upsert por clave, la validación
de FKs y la re-sincronización de secuencias, y un backup que escribiera en la
BD de otro sería un agujero de arquitectura, no un atajo.

**La copia de backup es COMPLETA, no lean.** Cada servicio proyecta lo que
lee: statistics solo guardaba los campos que su calculadora cruza, pero el
export necesita `descripcion`, `imagen`, `contacto`, fechas y `IsDeleted` para
restituir el fichero tal cual. Misma cola de eventos, tres tablas de formas
distintas — el contrato es uno y el espejo de cada servicio refleja lo que ese
servicio lee.

> ⚠️ **El trade-off honesto de exportar de una copia**: el backup ya no
> depende de que catalog esté vivo, pero sí de que su copia esté **al día**
> (backfill + eventos, con la semántica at-least-once de §39.11). En un sistema
> real esto se diría con todas las letras: un backup se genera desde la FUENTE,
> no desde un espejo eventual. Aquí se asume la copia como válida porque el
> flujo completo (outbox + cola + backfill) está garantizado — y es exactamente
> el matiz que hay que saber ver en una arquitectura de proyecciones.

**Hallazgo medido: el `isDeleted` que nunca llegó.** Los DTOs **públicos** de
catalog no traen el campo `isDeleted` (los listados solo devuelven visibles),
así que el mapeo del export escribía **siempre `false`** — un backup con
`incluirBorrados=true` reinsertaba los borrados como **activos** en el
round-trip. La proyección sí lo guarda (llega en el evento `Proyectar*` y el
backfill lo marca según la pasada de consulta), así que B4 lo corrige de paso:

| | Antes (Refit en cada export) | Después (proyección) |
| --- | --- | --- |
| Lectura del export | 6+ llamadas paginadas (+2 con borrados) | 1 consulta a `backup_db` |
| JWT reenviado | sí (proveedores exige ADMIN) | no (solo backfill e import) |
| `isDeleted` en el fichero | siempre `false` (los DTOs públicos no lo traían) | real, el de la copia |
| Catálogo caído | export caído | export sigue funcionando |
| Import | endpoints internos de catalog | **igual** (el dueño escribe) |

**El backfill, la misma lección por tercera vez.** catalog siembra antes de
que exista la cola de backup → los eventos de la siembra se pierden →
instantánea al arrancar: productos y categorías por las rutas públicas
(visibles + `?isDeleted=true`) y proveedores por la **ruta interna de B3**, que
ahora acepta `?isDeleted=true` también (la rama de borrados replica el filtro
del dueño con `IgnoreQueryFilters`, recorriendo sus páginas). Comprobación por
tabla, reanudable, con guarda de claves anti-solapamiento — idéntico al patrón
de B1/B2/B3.

| | B1 · graphql | B2 · graphql (pedidos) | B3 · statistics | **B4 · backup** |
| --- | --- | --- | --- | --- |
| Cola | `catalogo-proyeccion` | `pedidos-proyeccion` | `estadisticas-proyeccion` | `backup-proyeccion` |
| Campos de la copia | completa (sirve queries) | completa (FKs en cascada) | *lean* (los que calcula) | **completa** (los que exporta) |
| Borrados en el backfill | sí | sí | solo contador | **sí, en las 3 entidades** |
| Serial (`ConcurrentMessageLimit=1`) | ✅ | ✅ | ✅ | ✅ |
| Sigue por Refit | mutaciones | mutaciones | **nada en runtime** (solo backfill) | **import** |

### 39.13.5. B4b: statistics deja de preguntar por pedidos y usuarios

El slice que quedó aplazado en B3. Hasta ahora `statistics` leía su catálogo de
su copia, pero **seguía llamando por Refit a orders (todos los pedidos en cada
vista) y a identity (todos los usuarios, paginados)**. Con este cierre, de las
fuentes que cruzan sus 9 vistas solo queda **el histórico de precios** — y ese
no se migra porque historical es CONSUMIDOR de eventos, no publica (será su
slice cuando toque):

```mermaid
flowchart LR
    subgraph ord["orders · dueño"]
        OC["commands (6 publicaciones<br/>desde B2)"]
    end
    subgraph idn["identity · dueño"]
        IC["SignUp · CreateUser · Update<br/>Delete · Avatar · OAuth<br/>(outbox de EF, P5)"]
    end

    OC -->|"ProyectarPedido"| B["RabbitMQ<br/>exchange fanout"]
    IC -->|"ProyectarUsuario<br/>(NUEVO en B4b)"| B

    subgraph st["statistics"]
        Q["cola<br/>estadisticas-proyeccion"]
        C["Estadisticas<br/>ProyeccionConsumer"]
        DB[("statistics_db<br/>+ pedidos_proyeccion<br/>+ usuarios_proyeccion")]
        Q --> C --> DB
        CALC["EstadisticasCalculator<br/>(intocado)"] --> DB
    end

    B --> Q

    style B fill:#e67e22,color:#fff
    style DB fill:#27ae60,color:#fff
    style IC fill:#16a085,color:#fff
```

**Identity se estrena como publicador.** Llevaba toda la serie publicando un
solo mensaje (el email de bienvenida); ahora publica `ProyectarUsuario` en
**todos los puntos de mutación** de una cuenta: signup público, alta por
administrador, login externo que crea la cuenta, actualización, borrado lógico
y avatar. El patrón es el mismo que en catalog (B1), con el matiz del outbox:
**se publica ANTES del último `SaveChanges`** — con el outbox de EF, o la fila
del mensaje nunca se guarda (el bug medido en B1). La contraseña nunca viaja
en el mensaje.

> 🎓 **Por qué publicar también en el avatar**, si no cambia ningún campo
> proyectado: porque un espejo no debe depender de adivinar qué campos toca
> cada comando. El upsert es idempotente — publicar el mismo estado es un
> no-op barato; NO publicar y descubrir después que un campo sí cambiaba es
> caro.

**Copias LEAN, como en B3.** `usuarios_proyeccion` guarda solo lo que cruzan
las vistas (clave, nombre, alta, borrado) y `pedidos_proyeccion` +
`pedido_items_proyeccion` lo que necesita la calculadora (total, estado,
líneas congeladas, fechas). Tres servicios, tres copias de tres formas — el
contrato es uno y el espejo refleja **lo que cada servicio lee**.

**Backfill por las rutas internas de siempre.** identity arranca el 1º y
orders el 6º: sus siembras se publican con la cola de statistics aún
inexistente → los eventos se pierden (la lección de B2, ya conocida). La
instantánea se hace por `GET /internal/pedidos` (creada en B2) y
`GET /internal/users/activos` (ya existía): sin JWT, sin problema de 401.
Comprobación por tabla, reanudable, como en todos los slices.

**Qué NO cambia:** el `EstadisticasCalculator` ni una línea — el repositorio
construye los mismos `Pedido`/`Producto`/… que construía el mapeo de snapshots
de Refit, así que los números de las 9 vistas salen idénticos. Y una limpieza
de fondo: desaparecen del servicio los `Mapear` de pedidos, el bucle de
paginación de usuarios y los dos clients Refit — que quedan vivos **solo**
para el backfill, igual que `ICatalogApi` en B3.

### 39.13.6. El histórico de precios: el último Refit de statistics

Con pedidos y usuarios migrados, le quedaba a `statistics` **una sola lectura
Remota**: la serie de precios de un producto, que pedía a historical en cada
consulta de la vista `precios`. Este slice la cierra — y con él, **statistics
ya no llama a nadie en tiempo de ejecución**: sus cuatro clients Refit viven
únicamente para los backfills de arranque.

```mermaid
flowchart LR
    subgraph hst["historical · dueño de la serie"]
        BUS["RegistrarPrecioHistorico<br/>(consumidor del bus)"]
        API["POST /internal/historial/precios<br/>(dual-write)"]
        SVC["HistorialService<br/>UNA sola funnel"]
        CASS[("Cassandra<br/>serie por producto")]
        BUS --> SVC
        API --> SVC
        SVC --> CASS
        SVC -->|"ProyectarPrecio<br/>(NUEVO: historical publica)"| B["RabbitMQ"]
    end

    subgraph st["statistics"]
        Q["cola<br/>estadisticas-proyeccion"]
        C["Estadisticas<br/>ProyeccionConsumer"]
        DB[("statistics_db<br/>+ precios_proyeccion<br/>(append por producto)")]
        Q --> C --> DB
        VIEW["vista precios<br/>GET /estadisticas/precios"] --> DB
    end

    B --> Q

    style B fill:#e67e22,color:#fff
    style DB fill:#27ae60,color:#fff
    style SVC fill:#34495e,color:#fff
```

**Historical se estrena como publicador — y con un matiz nuevo: es un APPEND.**
Todos los contratos anteriores eran *upsert por clave* (el estado completo de
una entidad); `ProyectarPrecio` es **una fila nueva en una serie**. La clave
del punto es **(ProductoId, Fecha)** y ese par se convierte en la clave
compuesta de `precios_proyeccion`: un mensaje repetido choca contra la clave y
el consumidor lo descarta — la idempotencia del append vive en la BD, no en la
lógica. (La cola ya iba serial con `ConcurrentMessageLimit = 1`, así que ni
siquiera hay carrera entre comprobar e insertar.)

| Pieza | Decisión | Por qué |
| --- | --- | --- |
| **Dónde se publica** | `HistorialService.RegistrarPrecioAsync` — la ÚNICA funnel por la que pasan el consumer del bus y la ruta interna de dual-write | Un solo punto de publicación cubre los dos caminos de escritura |
| **Quién genera la `Fecha`** | El servicio, ANTES de escribir | La misma fecha se guarda en Cassandra y viaja en el mensaje: las claves de fuente y copia coinciden exactamente |
| **¿Y si falla el publish?** | Mejor esfuerzo, con su propio `try/catch` | historical es el único dueño **sin BD relacional** (Cassandra no tiene outbox en MassTransit): no existe transacción posible entre la serie y el mensaje. Misma filosofía degradada que todo lo demás aquí — la copia queda stale hasta el siguiente punto |
| **¿Y si falla el store?** | **NO se publica** | La copia nunca debe tener un punto que la fuente no tenga |

> 🎓 **El orden importa**: guardar → publicar. Al revés, un broker caído haría
> que la copia tuviera puntos fantasma; así, el peor caso es la copia
> *retrasada*, nunca *adelantada*.

**Backfill por ventanas (sin tocar el contrato del dueño).** La ruta interna
de serie limita cada consulta a **200 puntos** — el mismo techo que usa la
vista. Para importar la serie COMPLETA se pide de más reciente a más antiguo
moviendo `hasta` un tick por debajo del punto más antiguo de cada ventana
hasta agotarla; reanudable **por producto** (si un producto ya tiene puntos,
se salta). Copia exacta sin ampliar el límite del dueño ni crear rutas nuevas.

**Estado final de la Fase B en statistics:**

| Lectura | Antes | Ahora |
| --- | --- | --- |
| Catálogo (productos/categorías/proveedores) | Refit por vista (B3) | `statistics_db` |
| Pedidos | Refit por vista (B4b) | `statistics_db` |
| Usuarios | Refit paginado (B4b) | `statistics_db` |
| Serie de precios | Refit por consulta | `statistics_db` (append) |
| **En runtime** | 4 clients Refit | **0 — nada se llama** |

Los cuatro clients Refit (`ICatalogApi`, `IOrdersApi`, `IUsersApi`,
`IHistorialApi`) quedan vivos **solo** para los backfills de arranque — mismo
criterio de siempre: leer sin preguntar; el Refit solo para la instantánea.

---

**Ver también**: [35 · Arquitectura de microservicios](35-arquitectura-microservicios.md) ·
[37 · Resiliencia (Polly)](37-resiliencia-polly.md) ·
[38 · Comunicación entre microservicios](38-comunicacion-microservicios.md) ·
[23 · Email Services](23-email-services.md) ·
[26 · Testing](26-testing.md) ·
[14 · MediatR, CQRS y eventos](14-mediatr-cqrs-eventos.md)
