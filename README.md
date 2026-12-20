# TiendaDawApi-Messaging-RabbitMQ-NetCore

Ejemplo de Apis en Microservicios para 2DAW Desarrollo Web en Entornos Servidor. Implementación de comandos y eventos con RabbitMQ y MassTransit en C#/.NET

## Índice

- [Estado](#estado)
- [Stack](#stack)
- [Mensajería en una imagen](#mensajería-en-una-imagen)
- [Estructura](#estructura)
- [Puesta en marcha](#puesta-en-marcha)
- [Tests](#tests)
- [Documentación](#documentación)

## Estado

**Fase de mensajería completa.** El proyecto parte del código de
`TiendaDawApi-MicroServices-ApiGateway-NetCore` (9 microservicios + API Gateway)
y ha migrado la comunicación **fire-and-forget** entre servicios —emails, borrado
de archivos, histórico de precios— de REST/Refit a **mensajería asíncrona** con
RabbitMQ + MassTransit y **outbox transaccional**: con el broker caído, la
operación principal sigue funcionando y **ningún aviso se pierde**.

| Qué | Estado |
| --- | --- |
| Email, borrado de imagen y precio histórico | ✅ por el bus (3 colas, 3 consumidores) |
| Outbox transaccional (PostgreSQL + MongoDB) | ✅ broker caído → fila persistida → entrega al volver |
| Transacción única (negocio + mensaje en un solo commit) | ✅ en catalog, identity y orders |
| Deduplicación de duplicados (D11) | ✅ inbox de MassTransit en `email` (SQLite): mismo `MessageId` ×2 → **1 email** |
| Tests | ✅ unit + integración con Testcontainers (PostgreSQL, MongoDB, Cassandra y **contenedor RabbitMQ real**); el recuento vive en la salida de `dotnet test`, no aquí |
| Suites E2E | ✅ 4 canales (Automation, Newman, Bruno local, Bruno Docker) |
| **Fase B · proyecciones** | ✅ **COMPLETA**: GraphQL lee de `graphql_db` productos, categorías **y pedidos**; **statistics** lee de `statistics_db` su catálogo, **sus pedidos y sus usuarios** (identity publica `ProyectarUsuario` desde B4b — solo el histórico sigue por Refit); **backup** exporta desde `backup_db` (el import sigue escribiendo en catalog). Cuatro colas de proyección, cinco backfills reanudables — ver [39 §39.13](doc/39-mensajeria-rabbitmq-masstransit.md) |

Las lecturas síncronas (queries) y el gateway **siguen en REST**: no cambia la
API pública ni las suites E2E. El criterio es simple — *si hace falta la
respuesta → REST; si solo hace falta que pase algo → bus*.

## Stack

- **C# / .NET** — versiones centralizadas en `Directory.Packages.props`
- **RabbitMQ** (broker) + **MassTransit 8.5.11** (framework de mensajería, pineado: la v9 es comercial)
- Gateway **YARP** · **Refit + Polly** para las llamadas síncronas entre servicios
- **PostgreSQL**, **MongoDB** (con réplica set, requisito del outbox) y **Cassandra** (una base de datos por servicio)

## Mensajería en una imagen

```mermaid
flowchart LR
    subgraph productores
        ID["identity"]
        CAT["catalog"]
        ORD["orders"]
    end

    OX["Outbox<br/>(misma transacción<br/>que el negocio)"] --> DS["Delivery service"]

    ID -.->|"bienvenida"| OX
    ORD -.->|"2 avisos de pedido"| OX
    CAT -.->|"producto · imagen · precio"| OX

    DS --> B["RabbitMQ"]

    B --> Q1["enviar-email"]
    B --> Q2["borrar-archivo"]
    B --> Q3["registrar-precio-historico"]

    Q1 --> MAIL["email"]
    Q2 --> STO["storage"]
    Q3 --> HIST["historical"]

    style B fill:#f1c40f,color:#000
    style OX fill:#27ae60,color:#fff
    style MAIL fill:#f1c40f,color:#000
    style STO fill:#3498db,color:#fff
    style HIST fill:#e74c3c,color:#fff
```

| Contrato | Publica | Consume | Qué hace |
| --- | --- | --- | --- |
| `EnviarEmail` | identity, catalog, orders | **email** | Encola el aviso en el `Channel` → SMTP en segundo plano |
| `BorrarArchivo` | catalog | **storage** | Borra la imagen de producto (idempotente) |
| `RegistrarPrecioHistorico` | catalog | **historical** | Escribe el punto de precio en las series de Cassandra |

> **Fase B** añade los contratos `Proyectar{Producto,Categoria,Proveedor,Pedido,Usuario}`
> (*event-carried state transfer*): publican catalog, orders o identity y
> consumen **graphql**, **statistics** y **backup**, **una cola por servicio**
> sobre el mismo exchange. Detalle en [39 §39.13](doc/39-mensajeria-rabbitmq-masstransit.md).

**Por qué el bloque verde (`Outbox`) es lo importante**: el mensaje se escribe
**dentro de la misma transacción que el negocio**. Si RabbitMQ está caído, la
fila espera en la BD; cuando el broker vuelve, el delivery service la envía. Es
la diferencia entre *reintentar un fallo* y *no perder el mensaje nunca*.

Detalle completo (diagramas, decisiones y porqué): guía
[doc/39 · Mensajería con RabbitMQ y MassTransit](doc/39-mensajeria-rabbitmq-masstransit.md).

## Estructura

```
Gateway/               API Gateway (YARP) - única puerta pública
Services/              9 microservicios (<Servicio> + <Servicio>.Tests)
BuildingBlocks/        Capa compartida: JWT, resiliencia Refit, mensajería (contratos)
doc/                   39 guías didácticas (índice en Documentación)
tests/E2E/             4 suites: Automation, Postman, Bruno local y Bruno Docker
docker-compose.*.yml   Infraestructura (desarrollo y producción)
```

## Puesta en marcha

```bash
# 1. Infraestructura (PostgreSQL, MongoDB, Cassandra y RabbitMQ)
docker compose -f docker-compose.local.yml up -d

# 2. Arrancar los servicios en local (ver Start-Api.ps1)
```

En producción la topología completa está en `docker-compose.prod.yml`: los
servicios no exponen puertos al exterior, solo el gateway (RabbitMQ y las UIs de
gestión solo en la red interna).

## Tests

- **Suites unit/integración**: `dotnet test TiendaApi.slnx` — todas en verde,
  incluye integración con Testcontainers (PostgreSQL, MongoDB, Cassandra y
  **contenedor RabbitMQ real**). El recuento exacto cambia con cada tarea:
  míralo en la salida del propio comando.
- **E2E**: 4 suites contra el gateway en `:5000` — Automation (Node), Newman
  (Postman), Bruno local y Bruno Docker. Requiere la API completa y las BDs
  limpias. **Regla: un canal por reset** (`.\Start-Api.ps1 -SinBuild` antes de
  cada uno) — los nombres de test son literales iguales entre colecciones y los
  residuos chocan con los índices únicos.
- **Prueba de recuperación del outbox** (la que conviene ver en clase):

```bash
docker stop tienda-local-rabbitmq      # caemos el broker
# → crear producto, usuario y pedido: todo responde 200/201
# → SELECT count(*) FROM "OutboxMessage"  ⇒ 2 (catalog) y 1 (identity)
# → outbox.messages en orders_db          ⇒ 2
docker start tienda-local-rabbitmq      # lo devolvemos
# → 4 emails entregados + precio registrado
# → outbox drenado a 0 en los tres servicios
```

## Documentación

Las 39 guías viven en [`doc/`](doc/). Las que explican **esta** variante y su
evolución:

| Guía | Para qué |
| --- | --- |
| [39 · Mensajería con RabbitMQ y MassTransit](doc/39-mensajeria-rabbitmq-masstransit.md) | **La guía de este repo**: bus, outbox, transacción única, tests y qué cambió respecto al monolito |
| [38 · Comunicación entre microservicios](doc/38-comunicacion-microservicios.md) | El canal **síncrono** (REST + Refit) y el mapa de dependencias |
| [37 · Resiliencia (Polly)](doc/37-resiliencia-polly.md) | Timeouts, reintentos y cortacircuitos para las llamadas síncronas |
| [36 · API Gateway (YARP)](doc/36-api-gateway-yarp.md) | La única puerta pública y el mapa de rutas |
| [35 · Arquitectura de microservicios](doc/35-arquitectura-microservicios.md) | La visión completa: 9 servicios, una BD por servicio |
| [14 · MediatR, CQRS y eventos](doc/14-mediatr-cqrs-eventos.md) | El mismo MediatR que aquí da servicio al pipeline (commands, notifications y behaviors) |
