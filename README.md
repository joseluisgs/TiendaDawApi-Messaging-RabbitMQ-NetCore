# TiendaDawApi · Mensajería con RabbitMQ y MassTransit 📨

![banner](./banner.png)

[![.NET](https://img.shields.io/badge/.NET-10-blue)](https://dotnet.microsoft.com/)
[![ASP.NET Core](https://img.shields.io/badge/ASP.NET%20Core-10-blue)](https://dotnet.microsoft.com/en-us/apps/aspnet)
[![C#](https://img.shields.io/badge/C%23-14-blue)](https://docs.microsoft.com/en-us/dotnet/csharp/)
[![EF Core](https://img.shields.io/badge/EF%20Core-10-blue)](https://learn.microsoft.com/en-us/ef/core/)
[![RabbitMQ](https://img.shields.io/badge/RabbitMQ-4--management--alpine-orange)](https://www.rabbitmq.com/)
[![MassTransit](https://img.shields.io/badge/MassTransit-8.5.11-blue)](https://masstransit.io/)
[![YARP](https://img.shields.io/badge/API%20Gateway-YARP-blue)](https://microsoft.github.io/reverse-proxy/)
[![OAuth2](https://img.shields.io/badge/OAuth%202.0-Google%20%7C%20GitHub%20%7C%20Microsoft-blue)](https://learn.microsoft.com/en-us/aspnet/core/security/authentication/social/)
[![Docker](https://img.shields.io/badge/Docker-despliegue%20prod-2496ED)](https://www.docker.com/)

**Ejemplo educativo de uso de APIs para el desarrollo de servicios backend en .NET 10 ASP.NET Core y C# 14, con arquitectura de microservicios, API Gateway (YARP) y mensajería asíncrona con RabbitMQ + MassTransit.**

Una API de comercio electrónico repartida en **9 microservicios + un API Gateway**, cada uno con **su propia base de datos**, comunicados con **REST (Refit)** para lo que exige respuesta y con **RabbitMQ + MassTransit + outbox transaccional** para lo que solo exige que pase algo: con el broker caído, la operación principal sigue funcionando y **ningún aviso se pierde**. Además, desde la **Fase B** los agregadores leen sus propias copias por el bus (*event-carried state transfer*): **statistics ya no llama a nadie en tiempo de ejecución**.

Este proyecto es la cuarta versión de la serie **TiendaDawApi**:

- [TiendaDawApi-NetCore](https://github.com/joseluisgs/TiendaDawApi-NetCore) — API REST completa (punto de partida).
- [TiendaDawApi-Cqrs-MediatR-NetCore](https://github.com/joseluisgs/TiendaDawApi-Cqrs-MediatR-NetCore) — refactor a **CQRS con MediatR**.
- [TiendaDawApi-MicroServices-ApiGateway-NetCore](https://github.com/joseluisgs/TiendaDawApi-MicroServices-ApiGateway-NetCore) — descomposición en **microservicios + API Gateway (YARP)**.
- **Este proyecto** — migra la comunicación *fire-and-forget* entre servicios (emails, borrado de imagen, histórico de precios) de REST/Refit a **mensajería asíncrona** con outbox, y añade la **Fase B**: cada agregador mantiene su propia copia de lectura con eventos.

## 🎯 Descripción

TiendaDaw API Mensajería es una serie de servicios backend desarrollados con .NET 10 ASP.NET Core y C# 14 que implementa una API RESTful completa para una tienda en línea, **repartida por subdominios** y con una capa de mensajería de verdad: comandos y eventos con RabbitMQ, outbox transaccional en los tres servicios escritores y proyecciones de lectura mantenidas por eventos. Mismo comportamiento, mismos endpoints y las mismas suites E2E que el monolito del que procede: el cliente **no nota** nada.

- 🚪 **API Gateway (YARP)**: única puerta pública; mapa de rutas por prefijo, auth en el borde, CORS, rate limit, Swagger **agregado** y proxy de hubs
- 🏪 **Catálogo**: productos, categorías y proveedores con **CQRS interno** (escritura en PostgreSQL, lectura desnormalizada en MongoDB) y **publicador estrella** del bus (11 puntos de publicación)
- 🛒 **Pedidos**: estados con documentos embebidos en MongoDB; transacción del monolito → validación + descuento atómico en `catalog`; **publica** sus eventos con outbox de MongoDB
- 👥 **Usuarios**: autenticación **solo Identity + JWT + OAuth 2.0** (Google, GitHub, Microsoft); emisión única en `identity`, validación **doble** (gateway + cada servicio) y publicación de `ProyectarUsuario` en cada mutación
- 📨 **Mensajería (RabbitMQ + MassTransit)**: 3 colas de avisos (email, borrado de imagen, precio histórico) + **4 colas de proyección**, con **outbox transaccional** en PostgreSQL y MongoDB, transacción única (negocio + mensaje en un solo commit) y dead-letter inspeccionable
- 📊 **Fase B · proyecciones**: `graphql_db`, `statistics_db` y `backup_db` — los agregadores **leen sus copias** mantenidas por eventos (*event-carried state transfer*) y sus backfills son reanudables; **statistics no hace ninguna llamada Refit en runtime**
- 🔁 **Resiliencia (Polly)**: timeout por intento, reintento por verbo y cortacircuitos **por backend** entre servicios
- 🧪 **Testing**: unit + integración con Testcontainers (incl. **contenedor RabbitMQ real**) y **4 suites E2E** (Automation, Newman, Bruno local y Bruno Docker) contra el gateway
- 🐳 **Docker de producción**: 10 Dockerfiles multi-stage, compose completo y `.env` unificados; **solo el gateway publica puerto**
- 🗃️ **Deduplicación (D11)**: inbox de MassTransit en `email` (SQLite) — un `MessageId` repetido se procesa **una sola vez**

## 📑 Tabla de Contenidos

- [TiendaDawApi · Mensajería con RabbitMQ y MassTransit 📨](#tiendadawapi--mensajería-con-rabbitmq-y-masstransit-)
  - [🎯 Descripción](#-descripción)
  - [📑 Tabla de Contenidos](#-tabla-de-contenidos)
  - [✨ Características](#-características)
  - [🚀 Tecnologías](#-tecnologías)
  - [🏃‍♂️ Inicio Rápido](#-inicio-rápido)
    - [Desarrollo Local](#desarrollo-local)
    - [Desarrollo en Producción con Docker](#desarrollo-en-producción-con-docker)
  - [🧪 Estrategia de Testing](#-estrategia-de-testing)
    - [Ejecución de Tests](#ejecución-de-tests)
    - [Tests E2E con Automation, Newman y Bruno](#tests-e2e-con-automation-newman-y-bruno)
  - [📚 Documentación](#-documentación)
  - [📂 Estructura del Proyecto](#-estructura-del-proyecto)
  - [🗺️ Arquitectura de Microservicios](#️-arquitectura-de-microservicios)
  - [🚪 API Gateway (YARP)](#-api-gateway-yarp)
  - [🔔 Mensajería con RabbitMQ y MassTransit](#-mensajería-con-rabbitmq-y-masstransit)
    - [Avisos (fire-and-forget)](#avisos-fire-and-forget)
    - [Outbox transaccional](#outbox-transaccional)
    - [Fase B · proyecciones con eventos](#fase-b--proyecciones-con-eventos)
    - [Deduplicación de duplicados (D11)](#deduplicación-de-duplicados-d11)
    - [Prueba de recuperación del broker](#prueba-de-recuperación-del-broker)
  - [🔁 Resiliencia entre servicios (Polly)](#-resiliencia-entre-servicios-polly)
  - [🗄️ Estrategia Multi-Base de Datos](#️-estrategia-multi-base-de-datos)
  - [🔐 Seguridad](#-seguridad)
  - [📡 Endpoints](#-endpoints)
  - [🐳 Despliegue y configuración por entornos](#-despliegue-y-configuración-por-entornos)
  - [👥 Usuarios Demo](#-usuarios-demo)
  - [📝 Licencia](#-licencia)
  - [👨‍💻 Autor](#-autor)

## ✨ Características

- 🚪 **API Gateway YARP**: `ReverseProxy:Routes` por prefijo; cambiar el destino de una ruta es un `ClusterId` (cero código)
- 🧩 **Una API = un subdominio**: 9 microservicios con par `<Servicio>` + `<Servicio.Tests>` en una sola solución (22 proyectos)
- 📨 **Bus con contrato**: RabbitMQ + MassTransit **8.5.11** (pineado: la v9 es comercial); endpoints por convención kebab-case, reintentos con backoff exponencial y cola `_error` (dead-letter) inspeccionable
- 🔒 **Outbox transaccional**: el mensaje se escribe en la MISMA transacción que el negocio — EF Core en `catalog` e `identity`, MongoDB en `orders`; con el broker caído la fila espera y el delivery service la envía al volver
- 🧾 **Transacción única**: behavior MediatR `TransactionBehavior` que envuelve `BeginTransaction → handler (escritura + publicación) → Commit` en los tres servicios escritores
- 📊 **Fase B · proyecciones**: `graphql` (catálogo y pedidos), `statistics` (catálogo, pedidos, usuarios y series de precios) y `backup` (export) leen sus **propias copias** — *event-carried state transfer*, una cola por servicio, backfills reanudables por tabla
- 📉 **Statistics sin llamadas en runtime**: sus 4 clients Refit viven **solo** para el backfill de arranque; el `EstadisticasCalculator` no cambió ni una línea
- 🗃️ **Deduplicación (D11)**: inbox de MassTransit en `email` sobre SQLite — mismo `MessageId` ×2 → **1 email**
- 📡 **SignalR solo al navegador**: los hubs viven en el servicio dueño (`/hubs/productos` → catalog, `/hubs/pedidos` → orders) y el gateway hace de proxy — **los WebSockets puros `/ws/*` no se replican** (excepción documentada del proyecto)
- 🔐 **Solo Identity + JWT + OAuth 2.0**: emisión única en `identity` (HS256), **validación doble** en gateway y en cada servicio (`BuildingBlocks/Jwt`)
- 📄 **Swagger agregado**: el gateway fusiona el `swagger.json` de los 10 servicios en **un solo documento** en `/swagger`
- 🔁 **Resiliencia con Polly**: timeout 10 s (lecturas) / 5 s (escrituras) por intento, reintento **por verbo** y cortacircuitos **por autoridad**
- ✅ **Paridad E2E**: la suite de la serie pasa **sin tocar aserciones** contra este proyecto (solo cambia la URL base `:5000`)

## 🚀 Tecnologías

- **.NET 10 con C# 14** - Plataforma principal
- **ASP.NET Core Web API** - Framework REST por servicio
- **RabbitMQ 4 (management)** - Broker de mensajes (UI de gestión solo en red interna)
- **MassTransit 8.5.11** - Framework de mensajería (outbox, consumidores, reintentos, dead-letter)
- **YARP** - API Gateway (reverse proxy con mapa de rutas en configuración)
- **ASP.NET Core Identity** - Autenticación y autorización + OAuth 2.0 externo
- **EF Core 10** - ORM con PostgreSQL (identity, catalog) + **outbox de MassTransit** + proyecciones de la Fase B
- **PostgreSQL 17** - `identity_db`, `catalog_db` y las copias de la Fase B (`graphql_db`, `statistics_db`, `backup_db`)
- **MongoDB 7.0** - `products_read` (read model), `orders_db` (pedidos + outbox)
- **Cassandra 5.0** - Series temporales con TTL nativo (histórico de precios y feed)
- **SQLite** - Inbox de deduplicación de `email` (fichero, sin contenedor)
- **Redis** - Caché distribuida con prefijos (solo lectura, nunca fuente de verdad)
- **Refit** - Clientes tipados REST entre servicios (contratos de interfaz)
- **Polly 8** - Resiliencia (Retry, CircuitBreaker, Timeout) entre microservicios
- **JWT + OAuth 2.0 (Google/GitHub/Microsoft)** - Auth solo Identity
- **MediatR** - CQRS Commands/Queries/Notifications dentro de cada servicio
- **FluentValidation** - Validaciones declarativas
- **HotChocolate** - GraphQL server (BFF)
- **SignalR** - Tiempo real hacia el navegador (proxy en el gateway)
- **NUnit + Moq + Testcontainers** - Unit e integración con BDs reales y **contenedor RabbitMQ**
- **Newman / Bruno / Node** - 4 suites E2E (colecciones + Automation runner)
- **Docker** - 10 Dockerfiles multi-stage + compose de producción completo
- **Serilog** - Logging estructurado por servicio

## 🏃‍♂️ Inicio Rápido

### Desarrollo Local

```bash
# Clonar repositorio
git clone https://github.com/joseluisgs/TiendaDawApi-Messaging-RabbitMQ-NetCore.git
cd TiendaDawApi-Messaging-RabbitMQ-NetCore

# Arranque completo en un solo comando (opciones más abajo)
powershell -ExecutionPolicy Bypass -File .\Start-Api.ps1
```

#### `Start-Api.ps1` — arranque completo en un solo comando

Script incluido en la raíz del proyecto. **Por defecto (sin opciones) hace TODO**, en este orden:

1. **Para los servicios** que ya estuvieran corriendo → se parte siempre de un estado limpio y determinista.
2. **Compila** la solución completa (`dotnet build TiendaApi.slnx`, 22 proyectos) y se detiene si hay errores.
3. **Arranca Docker** si el demonio no responde (espera hasta 3 minutos a Docker Desktop).
4. **Resetea las bases de datos** con `Reset-Database.ps1`: para los contenedores, **borra los volúmenes** y los recrea con sus datos de semilla (incluye RabbitMQ: colas y mensajes arrancan de cero).
5. **Lanza los 9 servicios uno a uno**, esperando su `/health` antes de pasar al siguiente, en este orden: `identity → storage → historical → email → catalog → orders → statistics → backup → graphql`. Antes de `historical` espera a que Cassandra acepte **`cqlsh`** de verdad y, si el primer intento falla, reintenta hasta 3 veces.
6. **Lanza el gateway al final** (`:5000`) y comprueba el `/health` agregado.
7. **Resumen final**: estado, URLs, ruta de los logs y — si algún servicio no responde — las últimas líneas de su log de error.

**Opciones:**

| Comando | Qué hace |
| --- | --- |
| `.\Start-Api.ps1` | **Por defecto**: para → compila → **resetea las BDs (borra datos)** → arranca todo en orden |
| `.\Start-Api.ps1 -SinReset` | Igual pero **sin borrar las BDs**: solo levanta los contenedores si faltan y conserva los datos existentes |
| `.\Start-Api.ps1 -SinBuild` | Salta la compilación: rearranque rápido usando lo ya compilado |
| `.\Start-Api.ps1 -Parar` | **Solo detiene** los 10 servicios; no compila ni arranca nada |

```powershell
powershell -ExecutionPolicy Bypass -File .\Start-Api.ps1             # limpio (borra las BDs)
powershell -ExecutionPolicy Bypass -File .\Start-Api.ps1 -SinReset  # conserva los datos
powershell -ExecutionPolicy Bypass -File .\Start-Api.ps1 -SinBuild  # rearranque rápido
powershell -ExecutionPolicy Bypass -File .\Start-Api.ps1 -Parar     # solo detener
```

**Logs**: cada servicio escribe en `%LOCALAPPDATA%\Temp\tienda-logs\` (`<servicio>-run.log` y `<servicio>-run.err.log`); si un servicio no levanta, el script imprime el final de su log de error automáticamente.

#### Arranque manual (alternativa)

```bash
# 1) Infraestructura (PostgreSQL, MongoDB, Cassandra, RabbitMQ + utilidades)
docker compose -f docker-compose.local.yml up -d

# 2) Compilar la solución completa (22 proyectos)
dotnet build TiendaApi.slnx

# 3) Arrancar los servicios (un proceso por puerto; cada uno siembra su BD al arrancar)
dotnet run --project Services/Identity --no-launch-profile      # :5101
dotnet run --project Services/Storage --no-launch-profile       # :5102
dotnet run --project Services/Historical --no-launch-profile    # :5103 (espera a la JVM de Cassandra: 30-60 s)
dotnet run --project Services/Email --no-launch-profile         # :5104
dotnet run --project Services/Catalog --no-launch-profile       # :5105
dotnet run --project Services/Orders --no-launch-profile        # :5106
dotnet run --project Services/Statistics --no-launch-profile    # :5107
dotnet run --project Services/Backup --no-launch-profile        # :5108
dotnet run --project Services/GraphQL --no-launch-profile       # :5109

# 4) El gateway — la única puerta pública
dotnet run --project Gateway --no-launch-profile                # :5000

# Comprobaciones
start http://localhost:5000/health      # 200 OK con el estado agregado de los servicios
start http://localhost:5000/swagger     # Swagger AGREGADO (fusiona el de los 10 servicios)
```

> **Nota:** las credenciales seed se crean automáticamente en cada servicio al arrancar
> (ver [Usuarios Demo](#-usuarios-demo)). Para un arranque limpio de las BDs:
> `.\Reset-Database.ps1` (bloquea hasta que las BDs estén sanas).

> **OAuth 2.0:** para activar los logins externos, configura los `ClientId`/`Secret` con
> `dotnet user-secrets` o variables de entorno y activa los proveedores en
> `appsettings.Development.json` (`Auth:{Provider}:Enabled = true`).

### Desarrollo en Producción con Docker

`docker-compose.prod.yml` levanta **los 10 servicios .NET + las bases de datos + RabbitMQ** en una red interna: **solo el gateway publica puerto**.

```bash
# Crear el .env de producción con tus variables (contraseñas, JWT_KEY, SMTP...)
cp .env.example .env
# Edita .env con tus contraseñas y configuración segura

# Construir y ejecutar todo
docker compose -f docker-compose.prod.yml up -d --build

# Comprobar
start http://localhost:5000/health

# Ver logs
docker compose -f docker-compose.prod.yml logs -f gateway

# Detener
docker compose -f docker-compose.prod.yml down
# Detener y eliminar volúmenes
docker compose -f docker-compose.prod.yml down -v
```

**Servicios incluidos:**

- **gateway** (puerto 5000): única puerta pública
- **identity, storage, historical, email, catalog, orders, statistics, backup, graphql**: solo red interna
- **PostgreSQL** (`identity_db`, `catalog_db`, `graphql_db`, `statistics_db`, `backup_db`), **MongoDB** (`products_read`, `orders_db`), **Cassandra** (keyspace `historical`), **RabbitMQ** (con management UI en red interna), **Redis** (caché con prefijos)

**Configuración por entornos:**

| Fichero | Papel |
| --- | --- |
| `appsettings.json` | Base (desarrollo local: `localhost:{puerto}`) |
| `appsettings.Production.json` | **Topología Docker sin secretos** (nombres de contenedor; solo lo carga Production) |
| `.env` (gitignored) | Secretos de producción → variables de entorno del compose (`Jwt__*` idénticos en todos los servicios, SMTP, OAuth, credenciales de RabbitMQ) |
| `.env.example` | Plantilla de producción |
| `.env.development` | Variables para desarrollo local |

## 🧪 Estrategia de Testing

Este proyecto implementa una pirámide de pruebas profesional:

- **Unit Tests**: handlers CQRS, servicios, consumidores y controladores — NUnit + Moq (sin dependencias)
- **Integration Tests**: bases de datos y broker reales con **Testcontainers** (PostgreSQL, MongoDB, Cassandra y **contenedor RabbitMQ real**)
- **E2E**: **4 suites** contra el gateway en `:5000` — Automation (Node), Newman (Postman) y Bruno (local y Docker)

### Ejecución de Tests

```bash
# 🚀 Ejecutar TODOS los tests (requiere Docker ejecutándose)
dotnet test TiendaApi.slnx
# → todas en verde · 0 fallos (el recuento cambia con cada tarea: míralo en la salida)
```

| Escenario | Comando | Docker |
| --- | --- | --- |
| **Solo unitarios** (rápido, sin dependencias) | `dotnet test --filter "FullyQualifiedName~Unit"` | ❌ |
| **Solo integración** (requiere servicios) | `dotnet test --filter "FullyQualifiedName~Integration"` | ✅ |
| **Todos** (unit + integración) | `dotnet test TiendaApi.slnx` | ✅ |

> **Regla de la serie — un canal E2E por reset**: los nombres de test son
> literales iguales entre colecciones y los residuos chocan con los índices
> únicos (`duplicate key ... IX_..._Nombre`). **Antes de CADA canal**:
> `.\Start-Api.ps1 -SinBuild` (reset + arranque en verde). Un canal que falle
> así no es bug: es ejecución sucia.

### Tests E2E con Automation, Newman y Bruno

Pruebas end-to-end de la API. **Requisito:** la API completa levantada en `http://localhost:5000` sobre BDs limpias (reset por canal).

#### Automation (Node)

```bash
# Chequea todos los controladores; sin instalar nada (Node 18+)
node tests/E2E/Automation/test-runner.mjs
# → OK total · KO 0 (sale con código 0 si todo OK, 1 si algo falla: listo para CI)
```

#### Postman (Newman)

```bash
# Con Docker (recomendado; informes en reports/)
cd tests/E2E/Postman-Cli
$env:BASE_URL="http://host.docker.internal:5000"   # el default del compose es :5031
docker compose up --build --abort-on-container-exit --exit-code-from newman
# → requests OK · assertions OK · 0 fallos (exit 0)
```

#### Bruno (CLI local)

```bash
# Runner propio: ordena las peticiones por número, respeta acentos (sin shell)
# y omite las peticiones type: ws (la CLI 4.2.x no soporta WS: límite de la
# herramienta; las WebSockets reales las cubre Automation)
node scripts/run-bruno-local.mjs
# → requests Passed · exit 0
```

#### Bruno (Docker)

```bash
cd tests/E2E/Bruno-Cli
docker compose up --build --abort-on-container-exit --exit-code-from bruno
# → requests Passed · exit 0
```

## 📚 Documentación

Para una comprensión profunda de la arquitectura y las tecnologías utilizadas, consulta los documentos en la carpeta [`doc/`](doc/) (39 guías):

### Fundamentos y Configuración
| #   | Documento                                                          | Descripción                    |
| --- | ------------------------------------------------------------------ | ------------------------------ |
| 01  | [Configuración proyectos .NET](doc/01-configuracion-proyectos-dotnet.md)  | IDEs, estructura, herramientas |
| 02  | [Arquitectura Pipeline HTTP](doc/02-arquitectura-pipeline-http.md) | Middlewares, Request/Response  |
| 03  | [Inyección Dependencias](doc/03-inyeccion-dependencias.md)         | DI Containers, Scopes          |

### API y Controllers
| #   | Documento                                             | Descripción                     |
| --- | ----------------------------------------------------- | ------------------------------- |
| 04  | [Controladores REST](doc/04-controladores-rest.md)    | Routing, Model Binding, Actions |
| 05  | [Validación en Cascada](doc/05-validacion-cascada.md) | Data Annotations, validaciones  |
| 06  | [REST Best Practices](doc/06-rest-best-practices.md)  | Convenciones REST               |

### Persistencia de Datos
| #   | Documento                                          | Descripción          |
| --- | -------------------------------------------------- | -------------------- |
| 07  | [Repository Pattern](doc/07-repository-pattern.md) | Abstracción de datos |
| 08  | [EF Core PostgreSQL](doc/08-ef-core-postgresql.md) | ORM relacional       |
| 09  | [MongoDB y Cassandra](doc/09-mongodb-cassandra.md)    | Base de documentos   |
| 10  | [Redis Caching](doc/10-redis-caching.md)           | Cache-Aside pattern  |

### Lógica de Negocio
| #   | Documento                                                  | Descripción                       |
| --- | ---------------------------------------------------------- | --------------------------------- |
| 11  | [Patrón Result](doc/11-patron-result.md)                   | Railway Oriented Programming      |
| 12  | [CQRS Commands Queries](doc/12-cqrs-commands-queries.md)   | Commands, Queries, Notifications  |
| 13  | [Servicios Negocio](doc/13-servicios-negocio.md)           | Servicios de aplicación           |
| 14  | [MediatR Eventos](doc/14-mediatr-cqrs-eventos.md)         | Pipeline Behaviors, Eventos      |
| 15  | [Pedidos y Transacciones](doc/15-pedidos-transacciones.md) | Transacciones, CQRS en pedidos   |
| 16  | [Mapeadores](doc/16-mapeadores.md)                         | AutoMapper vs extensiones         |
| 33  | [Estadísticas](doc/33-estadisticas.md)                     | Cálculo al vuelo de los datos     |
| 34  | [Backup y Restore](doc/34-backup-restore.md)               | Export/Import zip, json y csv     |

### Seguridad
| #   | Documento                                          | Descripción              |
| --- | -------------------------------------------------- | ------------------------ |
| 17  | [JWT Authentication](doc/17-jwt-authentication.md) | Manual e Identity + OAuth 2.0 |
| 18  | [Autorización Roles](doc/18-autorizacion-roles.md) | Policies, Roles          |
| 19  | [Seguridad HTTP](doc/19-seguridad-http.md)         | HSTS, HTTPS, Headers     |

### APIs Avanzadas
| #   | Documento                          | Descripción  |
| --- | ---------------------------------- | ------------ |
| 20  | [WebSockets](doc/20-websockets.md) | Tiempo real  |
| 21  | [GraphQL](doc/21-graphql.md)       | HotChocolate |

### Servicios Externos
| #   | Documento                                  | Descripción          |
| --- | ------------------------------------------ | -------------------- |
| 22  | [File Storage](doc/22-file-storage.md)     | Almacenamiento local |
| 23  | [Email Services](doc/23-email-services.md) | MailKit              |

### Tareas en Segundo Plano
| #   | Documento                                    | Descripción        |
| --- | -------------------------------------------- | ------------------ |
| 24  | [Background Jobs](doc/24-background-jobs.md) | Tareas programadas |

### Documentación
| #   | Documento                                        | Descripción         |
| --- | ------------------------------------------------ | ------------------- |
| 25  | [Documentación API](doc/25-documentacion-api.md) | Swagger, Versionado |

### Testing y Calidad
| #   | Documento                    | Descripción            |
| --- | ---------------------------- | ---------------------- |
| 26  | [Testing](doc/26-testing.md) | Unit, Integración, E2E |

### DevOps y Producción
| #   | Documento                                    | Descripción              |
| --- | -------------------------------------------- | ------------------------ |
| 27  | [Docker](doc/27-docker-ci-cd.md)             | Contenedores, pipelines  |
| 28  | [Logging](doc/28-logging.md)                 | Serilog, trazabilidad    |
| 29  | [Optimización](doc/29-optimizacion.md)       | Rendimiento              |
| 30  | [CI/CD con GitHub Actions](doc/30-ci-cd.md) | Pipelines, automatización |

### Arquitectura
| #   | Documento                                                 | Descripción                       |
| --- | --------------------------------------------------------- | --------------------------------- |
| 31  | [Clean Architecture](doc/31-clean-architecture.md)        | Capas, estructura                 |
| 32  | [Organización Program.cs](doc/32-organizacion-program.md) | Extension Methods, modularización |

### Microservicios, Gateway y Mensajería

| #   | Documento | Descripción |
| --- | --- | --- |
| 35  | [Arquitectura de Microservicios](doc/35-arquitectura-microservicios.md) | Topología, reglas, dueños de BD, CQRS interno, secuencia de pedido |
| 36  | [API Gateway (YARP)](doc/36-api-gateway-yarp.md) | Mapa de rutas, clusters, JWT en el borde, Swagger agregado, proxy de hubs |
| 37  | [Resiliencia (Polly)](doc/37-resiliencia-polly.md) | Timeout por intento, reintento por verbo, circuitos por autoridad |
| 38  | [Comunicación entre microservicios](doc/38-comunicacion-microservicios.md) | REST con Refit, mapa de dependencias, rutas internas |
| 39  | [Mensajería con RabbitMQ y MassTransit](doc/39-mensajeria-rabbitmq-masstransit.md) | **La guía de este repo**: bus, outbox, transacción única, colas, Fase B (proyecciones), deduplicación y qué cambió respecto al monolito |

## 📂 Estructura del Proyecto

```
TiendaDawApi-Messaging-RabbitMQ-NetCore/
├── TiendaApi.slnx                    # Solución única (22 proyectos)
├── docker-compose.local.yml          # BDs + RabbitMQ de desarrollo
├── docker-compose.prod.yml           # Producción: 10 servicios .NET + BDs + RabbitMQ (solo gateway público)
├── .env.example                      # Plantilla de variables de entorno (producción)
├── .env.development                  # Variables para desarrollo local
├── Reset-Database.ps1                # Reset de BDs (down -v + up + espera de salud)
├── Start-Api.ps1                     # Para → build → reset → arranca todo en orden
│
├── BuildingBlocks/                   # Capa compartida: SOLO infraestructura
│   ├── Http/                         #   Resiliencia Refit (Polly): política por verbo y circuitos
│   ├── Jwt/                          #   Emisión/validación JWT compartida (AddJwtAuthentication)
│   ├── Messaging/                    #   AddTiendaMessaging (bus) + CONTRATOS (EnviarEmail, BorrarArchivo,
│   │                                 #   RegistrarPrecioHistorico, Proyectar*)
│   └── ...
│
├── Gateway/                          # API Gateway (YARP): rutas, auth de borde, Swagger agregado, health
│   ├── Program.cs                    #   AddReverseProxy().LoadFromConfig + MapReverseProxy
│   ├── appsettings.json              #   ReverseProxy:Routes + ReverseProxy:Clusters
│   └── Infrastructures/              #   Health, Swagger agregado, middleware de borde
├── Gateway.Tests/
│
├── Services/                         # Un par por servicio: <Servicio> + <Servicio.Tests>
│   ├── Identity/        + Identity.Tests      # auth + users (Identity + JWT + OAuth) · outbox EF
│   ├── Catalog/         + Catalog.Tests       # productos (CQRS interno: PG → Mongo) · outbox EF · 11 publicaciones
│   ├── Orders/          + Orders.Tests        # pedidos (Mongo) + hub SignalR · outbox MongoDB
│   ├── Statistics/      + Statistics.Tests    # 9 vistas · statistics_db (proyecciones: catálogo, pedidos,
│   │                                          #   usuarios y precios) · 0 llamadas Refit en runtime
│   ├── Backup/          + Backup.Tests        # export/import · backup_db (copia de lectura)
│   ├── GraphQL/         + GraphQL.Tests       # BFF GraphQL · graphql_db (proyecciones)
│   ├── Storage/         + Storage.Tests       # imágenes (ficheros)
│   ├── Historical/      + Historical.Tests    # histórico y feed (Cassandra) · publica ProyectarPrecio
│   └── Email/           + Email.Tests         # cola SMTP + INBOX de dedup (SQLite)
│
├── tests/E2E/                        # Las 4 suites apuntando al gateway (:5000)
│   ├── Automation/                   # Runner Node (test-runner.mjs)
│   ├── Postman-Cli/                  # Colección Postman + compose de Newman
│   ├── Bruno-Local/                  # Colección Bruno para CLI local (runner scripts/)
│   └── Bruno-Cli/                    # Misma colección en Docker (usebruno/cli)
│
├── doc/                              # 39 guías técnicas (35-39: microservicios, gateway y mensajería)
│
└── README.md                         # Este archivo
```

### Descripción de Carpetas Principales

| Carpeta | Propósito |
| --- | --- |
| **BuildingBlocks** | Infraestructura compartida (JWT, Result, resiliencia Refit, **mensajería y contratos**). **Nunca** dominio de un servicio |
| **Gateway** | YARP: rutas por prefijo, validación de borde, Swagger agregado, health agregado |
| **Services/** | 9 microservicios; cada uno con sus Controllers, Services, Repositories, Validators, Consumers e Infrastructures |
| **tests/E2E** | Las 4 suites E2E, apuntando al gateway |
| **doc/** | 39 guías técnicas (34 reutilizadas de la serie + 5 de microservicios/gateway/mensajería) |

## 🗺️ Arquitectura de Microservicios

El proyecto implementa una **arquitectura de microservicios con API Gateway**: cada subdominio es un servicio independiente con sus endpoints, sus tests y su propia base de datos; el gateway (YARP) es la **única puerta de entrada**. Entre servicios conviven **dos canales**: REST (Refit) para lo que exige respuesta y **RabbitMQ + MassTransit** para lo que solo exige que pase algo.

### Diagrama general

```mermaid
flowchart TD
    subgraph Cliente
        B["Navegador / app<br/>REST + GraphQL + SignalR"]
    end

    subgraph GW["Puerta única · :5000"]
        G["api-gateway (YARP)<br/>enrutado · auth en el borde<br/>CORS · rate limit · Swagger agregado<br/>proxy de hubs"]
    end

    subgraph SVC["Microservicios (solo red interna)"]
        ID["identity :5101<br/>auth + users"]
        CAT["catalog :5105<br/>categorias · proveedores · productos<br/>(CQRS interno)"]
        ORD["orders :5106<br/>pedidos + hub SignalR"]
        STO["storage :5102<br/>imágenes"]
        HIST["historical :5103<br/>histórico + feed"]
        MAIL["email :5104<br/>cola SMTP + inbox"]
        EST["statistics :5107<br/>9 vistas (proyecciones)"]
        BKP["backup :5108<br/>export/import (proyección)"]
        GQL["graphql :5109<br/>BFF (proyecciones)"]
    end

    subgraph BUS["RabbitMQ · MassTransit"]
        Q1["3 colas de avisos"]
        Q2["4 colas de proyección"]
        OX["Outbox (misma transacción<br/>que el negocio)"]
    end

    subgraph DATA["Almacenamiento (una BD por dueño)"]
        PG1[("PostgreSQL<br/>identity_db · catalog_db")]
        PG2[("PostgreSQL<br/>graphql_db · statistics_db<br/>backup_db (proyecciones Fase B)")]
        MG1[("MongoDB<br/>products_read · orders_db")]
        CA[("Cassandra<br/>keyspace historical<br/>TTL 180 días")]
        RD[("Redis<br/>caché con prefijos")]
        FS[("Ficheros<br/>uploads/")]
        SQ[("SQLite<br/>email-inbox.db")]
    end

    B -->|REST| G
    B <-->|SignalR| G

    G --> ID
    G --> CAT
    G --> STO
    G --> HIST
    G --> MAIL
    G --> ORD
    G --> EST
    G --> BKP
    G --> GQL

    ID --> PG1
    CAT --> PG1
    CAT --> MG1
    CAT --> RD
    ORD --> MG1
    HIST --> CA
    STO --> FS
    MAIL --> SQ
    GQL --> PG2
    EST --> PG2
    BKP --> PG2

    OX --> Q1
    OX --> Q2
    CAT --> OX
    ID --> OX
    ORD --> OX

    style GW fill:#2980b9,color:#fff
    style ID fill:#16a085,color:#fff
    style CAT fill:#e67e22,color:#fff
    style ORD fill:#9b59b6,color:#fff
    style EST fill:#27ae60,color:#fff
    style BKP fill:#8e44ad,color:#fff
    style GQL fill:#e74c3c,color:#fff
    style MAIL fill:#f1c40f,color:#000
    style HIST fill:#34495e,color:#fff
    style STO fill:#1abc9c,color:#fff
    style BUS fill:#fff3cd,color:#000
```

### Principios del proyecto

| Principio | Detalle |
| --- | --- |
| **Una API = un subdominio** | Cada microservicio expone sus endpoints y nadie más toca sus datos |
| **Una base de datos por microservicio** | Ningún servicio consulta la BD de otro: **quien escribe un dato es su dueño**; las proyecciones de la Fase B son copias de LECTURA, no dominio ajeno |
| **El gateway es la única puerta** | Los servicios no se exponen al exterior; las rutas `/internal/*` no son alcanzables desde fuera |
| **Si hace falta la respuesta → REST; si solo hace falta que pase algo → bus** | El criterio que decide, en cada punto, qué canal se usa |
| **Sin compartir dominio** | `BuildingBlocks` solo lleva **infraestructura** (JWT, Result, clients Refit, resiliencia, contratos de mensajes) — nunca modelos ni repositorios de un servicio |

### Servicios

| Servicio | Responsabilidad | Endpoints | Almacén | Puerto |
| --- | --- | --- | --- | --- |
| **gateway** (YARP) | Enrutado, auth en el borde, CORS, rate limit, Swagger agregado, proxy de hubs | — | — | 5000 |
| **identity** | Auth **y** users juntos (Identity): registro, login, OAuth 2.0, perfiles, avatares, feed | `/api/v1/auth/*`, `/api/v1/users/*` | PostgreSQL `identity_db` | 5101 |
| **catalog** | Categorías + proveedores + productos con su **CQRS interno**; publica al bus con outbox | `/api/v1/{categorias,proveedores,productos}` | PostgreSQL `catalog_db` + MongoDB `products_read` + Redis | 5105 |
| **orders** | Pedidos (admin y `/me`), estados, hub SignalR de pedidos; publica con outbox de MongoDB | `/api/v1/pedidos/*` | MongoDB `orders_db` | 5106 |
| **historical** | Histórico de precios y feed (TTL 180 días); **publica** `ProyectarPrecio` | (interno) | Cassandra | 5103 |
| **email** | Cola de envío de emails (bienvenida, pedidos, producto creado, reportes); **inbox** de dedup | (interno) | SQLite (inbox) + SMTP | 5104 |
| **statistics** | Las 9 consultas de estadísticas: **TODO desde su proyección** (sin Refit en runtime) | `/api/v1/estadisticas/*` | PostgreSQL `statistics_db` | 5107 |
| **backup** | Export/import/formatos: **export** desde su copia; **import** escribe en catalog | `/api/v1/backup/*` | PostgreSQL `backup_db` | 5108 |
| **graphql** | BFF: mismas queries/mutations del monolito; **lee sus copias** y muta a los dueños | `/graphql` | PostgreSQL `graphql_db` | 5109 |
| **storage** | Imágenes subidas (dueño de los ficheros) | `/storage/*`, `/images/*` | Ficheros `uploads/` | 5102 |

### Comunicación interna: REST + bus

```mermaid
flowchart LR
    ORD["orders"] -->|"nombre / precio / stock<br/>y descuento atómico"| CAT["catalog"]
    ORD -->|"valida usuario"| ID["identity"]
    BKP["backup"] -->|"import escribe vía el dueño"| CAT
    GQL["graphql"] --> CAT
    GQL --> ID
    GQL --> ORD
    CAT -->|"serie de precios · feed (Refit)"| HIST["historical"]
    CAT -->|"guarda imagen (Refit)"| STO["storage"]

    CAT -.->|"avisos · puntos de precio<br/>**bus**"| BUS["RabbitMQ"]
    ID -.->|"email de bienvenida<br/>**bus**"| BUS
    ORD -.->|"avisos de pedido<br/>**bus**"| BUS
    BUS -.-> MAIL["email"]
    BUS -.-> STO
    BUS -.-> HIST

    CAT -.->|"Proyectar* · **bus**"| COPY["Copias Fase B<br/>graphql_db · statistics_db · backup_db"]
    ORD -.->|"ProyectarPedido"| COPY
    ID -.->|"ProyectarUsuario"| COPY
    HIST -.->|"ProyectarPrecio"| COPY

    style CAT fill:#e67e22,color:#fff
    style ORD fill:#9b59b6,color:#fff
    style ID fill:#16a085,color:#fff
    style BUS fill:#f1c40f,color:#000
    style COPY fill:#27ae60,color:#fff
```

Cada flecha continua es un **cliente Refit** (`I*Api`) con la política de resiliencia; cada trazo discontinuo es **el bus**. Las rutas `/internal/*` **no se publican en el gateway**: solo son alcanzables por la red interna. El detalle completo (incluido el mapa de dependencias actualizado) vive en [38 · Comunicación entre microservicios](doc/38-comunicacion-microservicios.md).

### Secuencia: crear un pedido

```mermaid
sequenceDiagram
    participant C as Cliente
    participant G as Gateway (:5000)
    participant O as orders (:5106)
    participant P as catalog (:5105)
    participant M as orders_db
    participant B as RabbitMQ
    participant E as email (:5104)

    C->>G: POST /api/v1/pedidos/me (Bearer)
    G->>G: valida JWT (firma, expiración, rol)
    G->>O: reenvía la petición
    O->>O: valida el DTO (FluentValidation)
    O->>P: GET /api/v1/productos/{id} (Refit)
    P-->>O: nombre, precio y stock
    O->>O: congela nombre y precio en el item
    O->>P: POST /internal/productos/{id}/stock/decremento
    P-->>O: 204 OK (o 422 stock insuficiente)
    O->>M: inserta pedido + mensaje de aviso en el OUTBOX (una transacción)
    M-->>O: commit
    O-->>G: 201 Created
    G-->>C: 201 Created
    par delivery service
        O->>B: el mensaje sale del outbox al broker
        B->>E: cola enviar-email
        E-->>E: Channel → SMTP en segundo plano
    and tiempo real
        O->>G: evento SignalR (hub /hubs/pedidos)
        G->>C: notificación en tiempo real
    end
```

> Si `email` está caído, el aviso **espera en la cola** (no se pierde): el pedido
> ya está commitado y el bus se encarga. Esa es la diferencia con el patrón
> *mejor esfuerzo* del monolito.

## 🚪 API Gateway (YARP)

El gateway es la **única puerta pública** del sistema: un proceso YARP **sin
lógica de negocio ni BD** que enruta por prefijo hacia el microservicio dueño de
cada recurso. El mapa completo vive en `Gateway/appsettings.json`
(`ReverseProxy:Routes` + `ReverseProxy:Clusters`): cambiar el destino de una
ruta es un `ClusterId` (cero código).

### Mapa de rutas

| Ruta (nombre) | Prefijo YARP | Destino | Contenido |
| --- | --- | --- | --- |
| `health` | `/health` | gateway | Health **agregado** de los servicios (200 OK / 503) |
| `version` | `/version` | gateway | Versión del gateway |
| `swagger` | `/swagger/{**catch-all}` | gateway | **Swagger agregado**: fusiona el `swagger.json` de los 10 servicios en un documento |
| `auth` | `/api/{version}/auth/{**catch-all}` | **identity** | Registro, login, OAuth 2.0 |
| `users` | `/api/{version}/users/{**catch-all}` | **identity** | Gestión de usuarios y perfiles |
| `categorias` | `/api/{version}/categorias/{**catch-all}` | **catalog** | CRUD de categorías |
| `proveedores` | `/api/{version}/proveedores/{**catch-all}` | **catalog** | CRUD de proveedores |
| `productos` | `/api/{version}/productos/{**catch-all}` | **catalog** | Productos (lecturas desde el read model) |
| `pedidos` | `/api/{version}/pedidos/{**catch-all}` | **orders** | 12 endpoints (ADMIN + `/me`) |
| `estadisticas` | `/api/{version}/estadisticas/{**catch-all}` | **statistics** | 9 vistas ADMIN |
| `backup` | `/api/{version}/backup/{**catch-all}` | **backup** | Export/import zip·json·csv |
| `storage` | `/storage/{**catch-all}` | **storage** | Ficheros e imágenes |
| `images` | `/images/{**catch-all}` | **storage** | Imágenes estáticas subidas |
| `graphql` | `/graphql` y `/graphql/{**catch-all}` | **graphql** | Queries/mutations + suscripciones |
| `hubs-productos` | `/hubs/productos/{**catch-all}` | **catalog** | Hub SignalR (incluye `/negotiate`) |
| `hubs-pedidos` | `/hubs/pedidos/{**catch-all}` | **orders** | Hub SignalR (incluye `/negotiate`) |

> **Versionado por parámetro de ruta** (`/api/{version}/…`): el gateway enruta
> **por recurso** sin hardcodear la versión — si la API pasa a `v2`, solo cambian
> los servicios. Las rutas internas (`/internal/*`) **no se sirven por el
> gateway**. Detalle completo en [36 · API Gateway (YARP)](doc/36-api-gateway-yarp.md).

## 🔔 Mensajería con RabbitMQ y MassTransit

**El problema original**: los avisos (email de bienvenida, avisos de pedido, borrado de imagen, precio histórico) eran llamadas REST *fire-and-forget* — si el receptor estaba caído, el aviso se perdía en silencio. **La solución**: un broker con contratos tipados y **outbox transaccional**.

### Avisos (fire-and-forget)

| Contrato | Publica | Consume | Qué hace |
| --- | --- | --- | --- |
| `EnviarEmail` | identity, catalog, orders | **email** | Encola el aviso en el `Channel` → SMTP en segundo plano |
| `BorrarArchivo` | catalog | **storage** | Borra la imagen de producto (idempotente) |
| `RegistrarPrecioHistorico` | catalog | **historical** | Escribe el punto de precio en las series de Cassandra |

### Outbox transaccional

```mermaid
flowchart LR
    CMD["El comando<br/>(crear producto, pedido…)"] --> TX["Transacción única<br/>BEGIN → negocio + fila outbox → COMMIT"]
    TX --> DS["Delivery service<br/>(polling)"]
    DS --> B["RabbitMQ"]
    B --> C["Consumidor<br/>(con reintentos)"]
    B -->|"3 reintentos agotados"| ERR["cola _error<br/>(dead-letter, inspeccionable)"]

    style TX fill:#27ae60,color:#fff
    style B fill:#f1c40f,color:#000
    style ERR fill:#e74c3c,color:#fff
```

- **EF Core outbox** en `catalog` e `identity` (tablas `OutboxMessage`/`OutboxState`/`InboxState`); **MongoDB transactional outbox** en `orders`.
- **Transacción única** con behavior MediatR `TransactionBehavior`: `BeginTransaction → handler (escritura + publicación) → Commit` — negocio y mensaje **juntos o ninguno**.
- **Reintentos** con backoff exponencial (3 intentos: 1 s → 30 s); agotados → **cola `_error`** nativa de MassTransit.
- ⚠️ **Aprendizaje documentado**: en MassTransit 8.5.11 hay que hacer `SaveChangesAsync` **antes** del `Commit`, o la fila del outbox nunca se guarda (bug medido y corregido en B1 — ver [doc/39 §39.13.1](doc/39-mensajeria-rabbitmq-masstransit.md)).

### Fase B · proyecciones con eventos

Los agregadores dejan de preguntar a los dueños en cada lectura: cada uno mantiene **su propia copia** alimentada por eventos *event-carried state transfer* — **una cola por servicio** sobre el mismo exchange fanout:

| Contrato | Publica | Copia | Contenido de la copia |
| --- | --- | --- | --- |
| `Proyectar{Producto,Categoria,Proveedor}` | catalog | `graphql_db` · `statistics_db` · `backup_db` | completa (GraphQL/backup) · *lean* (statistics) |
| `ProyectarPedido` | orders | `graphql_db` · `statistics_db` | pedido + líneas (FKs en cascada) |
| `ProyectarUsuario` | identity | `statistics_db` | clave, nombre, alta, borrado |
| `ProyectarPrecio` | historical | `statistics_db` | **append** por producto (clave `ProductoId+Fecha`) |

- **Colas**: `catalogo-proyeccion` (graphql) · `pedidos-proyeccion` (graphql) · `estadisticas-proyeccion` (statistics) · `backup-proyeccion` (backup) — todas con `ConcurrentMessageLimit = 1` (el orden del emisor manda: lección de B2).
- **Backfills reanudables**: al arrancar, si la copia está vacía se importa una instantánea por rutas internas (`/internal/*`, sin JWT) — porque la semilla se publica antes de que exista la cola y RabbitMQ descarta los mensajes sin binding.
- **Resultado**: `statistics` no hace **ninguna** llamada Refit en runtime; `graphql` y `backup` leen sus copias; el único Refit que queda en statistics es el backfill de arranque. Detalle completo en [doc/39 §39.13](doc/39-mensajeria-rabbitmq-masstransit.md).

### Deduplicación de duplicados (D11)

El contrato del bus es **at-least-once**: un mensaje puede repetirse. `storage` e `historical` son **idempotentes** por diseño, pero un email duplicado se nota — así que `email` lleva el **inbox de MassTransit** (`InboxState` sobre SQLite): un `MessageId` repetido se descarta **antes** del consumidor.

```bash
# La prueba (test de integración contra RabbitMQ real):
# mismo MessageId ×2 → 1 procesamiento + fila en InboxState
dotnet test --filter "FullyQualifiedName~EmailInboxDuplicadosIntegrationTests"
```

### Prueba de recuperación del broker

```bash
docker stop tienda-local-rabbitmq      # caemos el broker
# → crear producto, usuario y pedido: todo responde 200/201
# → SELECT count(*) FROM "OutboxMessage"  ⇒ filas persistidas (catalog e identity)
# → outbox.messages en orders_db          ⇒ filas persistidas
docker start tienda-local-rabbitmq      # lo devolvemos
# → los avisos se entregan y el outbox drenado a 0 en los tres servicios
```

## 🔁 Resiliencia entre servicios (Polly)

**El problema**: sin protección, un backend caído o colgado bloqueaba al cliente hasta el timeout por defecto de `HttpClient` (**100 s**).

**La solución** (`BuildingBlocks/Http/`): un `DelegatingHandler` aplica por petición la política que corresponde **según su verbo**, con circuitos **aislados por backend** (autoridad `scheme://host:puerto`):

| Verbo | Timeout por intento | Reintento | Cortacircuitos |
| --- | --- | --- | --- |
| **GET / HEAD** | 10 s | **2 reintentos** (backoff exponencial + jitter) ante 5xx/408/timeout/red | 5 fallos consecutivos → **15 s sin llamar** (luego reintenta en half-open) |
| **POST / PUT / DELETE** | 5 s | **Solo si la conexión nunca se estableció**: si el request llegó al servidor, reintentar podría duplicar stock o emails | Ídem, **por autoridad**: si cae `catalog` no se abre el circuito de `identity` |
| **4xx** | — | **Nunca**: es error de negocio; los 404/422 deben llegar a la primera | No cuenta como fallo |

## 🗄️ Estrategia Multi-Base de Datos

**Regla: una base de datos por microservicio**, con usuario de BD propio. El servidor físico se agrupa (pocos contenedores) para no saturar la máquina, pero los datos están separados.

| Base de Datos | Base / keyspace | Dueño | Contenido | Tipo |
| --- | --- | --- | --- | --- |
| **🐘 PostgreSQL** | `identity_db` | identity | Users y roles (Identity) + outbox de MassTransit | Relacional (FK) |
| **🐘 PostgreSQL** | `catalog_db` | catalog | Categorías, proveedores, productos (FKs entre sí) + outbox | Relacional (FK) |
| **🐘 PostgreSQL** | `graphql_db` | graphql | **Proyecciones Fase B**: catálogo y pedidos (copia de lectura) | Relacional (copia) |
| **🐘 PostgreSQL** | `statistics_db` | statistics | **Proyecciones Fase B**: catálogo, pedidos, usuarios y precios | Relacional (copia) |
| **🐘 PostgreSQL** | `backup_db` | backup | **Proyección Fase B**: copia completa para el export | Relacional (copia) |
| **🍃 MongoDB** | `products_read` | catalog | **Read model CQRS** desnormalizado | Documentos |
| **🍃 MongoDB** | `orders_db` | orders | Pedidos (documento embebido) + outbox de MassTransit | Documentos embebidos |
| **🗄️ Cassandra** | keyspace `historical` | historical | Serie de precios por producto + feed (**TTL nativo 180 días**) | Partición + clustering |
| **🗄️ SQLite** | `email-inbox.db` | email | **Inbox de deduplicación** (D11): `InboxState` por `MessageId` | Fichero |
| **🔴 Redis** | instancia con prefijos | catalog | Caché Cache-Aside (**nunca fuente de verdad**) | Key-value |
| **📁 Ficheros** | volumen `uploads/` | storage | Imágenes | Sistema de ficheros |

**Dentro de catalog** las FKs existen (y el read model se sincroniza con domain events + job reparador); **entre servicios no hay FKs ni joins** — la integridad la sostiene el REST y el dueño de cada dato. Las proyecciones de la Fase B son **copias de solo lectura**: el dominio de nadie vive en ellas.

## 🔐 Seguridad

La autenticación es **solo Identity** (JWT + OAuth 2.0): sin conmutador `Auth:Mode`. Los mismos roles `ADMIN`/`USER` que el monolito, con CORS, rate limit y security headers resueltos en el **gateway**.

- ✅ **Emisión única**: solo `identity` firma los tokens (HS256, clave compartida por configuración)
- ✅ **Validación doble**: en el **gateway** (rechazo temprano en el borde) y en **cada microservicio** (mismo código `BuildingBlocks/Jwt`)
- ✅ **OAuth 2.0 externo**: Google, GitHub y Microsoft (configurable por entorno)
- ✅ **Rutas internas protegidas**: `/internal/*` no se sirven por el gateway
- ✅ **Validación de entrada**: FluentValidation en los DTOs y manejo global de errores con el mismo shape que el monolito
- ✅ **Mismo contrato de errores**: 400 con lista de errores, 401, 403, 404 y 409 como en el monolito

### Diseño JWT: emisión única y validación doble

- **Emisión — SOLO identity**: `JwtService.cs` firma **HS256** con la clave simétrica `Jwt:Key`, `issuer`/`audience` y expiración (`Jwt:ExpireMinutes`). Ningún otro servicio emite tokens.
- **Validación — compartida en `BuildingBlocks/Jwt`**: un único código (`AddJwtAuthentication`) usado por el gateway **y** por cada servicio: firma, issuer, audience, vida útil (`ClockSkew = 0`) y las políticas (`default`, `RequireAdminRole`, `RequireUserRole`, `AdminOnly`). Lanza al arrancar si falta la sección `Jwt`.
- **Doble validación**: el gateway rechaza en el borde un token presente-pero-inválido (**401 aquí**, ni llega al servicio) y **cada servicio vuelve a validar** — la seguridad no depende de una sola capa.

```mermaid
sequenceDiagram
    participant C as Cliente
    participant G as Gateway (:5000)
    participant I as identity (:5101)
    participant S as Servicio destino

    rect rgba(41, 128, 185, 0.10)
    Note over C,I: LOGIN — emisión única en identity
    C->>G: POST /api/v1/auth/signin
    G->>I: proxy (rutas auth)
    I->>I: Identity verifica contraseña (PBKDF2)
    I-->>C: JWT firmado (HS256, 60 min)
    end

    rect rgba(34, 197, 94, 0.10)
    Note over C,S: PETICIÓN AUTENTICADA — validación doble
    C->>G: GET /api/v1/pedidos/me (Bearer)
    G->>G: AddJwtAuthentication: firma + expiración + rol
    alt token inválido
        G-->>C: 401 (rechazo en el borde, sin llegar al servicio)
    else token válido
        G->>S: proxy reenviando el Authorization
        S->>S: vuelve a validar (mismo código BuildingBlocks)
        S-->>G: 200 OK
        G-->>C: 200 OK
    end
    end
```

| Entorno | Cómo se comparten los valores `Jwt` |
| --- | --- |
| **Docker (prod)** | `docker-compose.prod.yml` inyecta `Jwt__Key`, `Jwt__Issuer`, `Jwt__Audience`, `Jwt__ExpireMinutes` **a todos los servicios** desde `.env` (mismo valor para todos) |
| **Desarrollo local** | La misma sección `Jwt` en cada `appsettings.json` (valores idénticos) |

> **Nota producción (HS256 vs RS256)**: en desarrollo/tests se usa HS256 (clave
> simétrica compartida: simple y la misma config en todos los nodos). Con varios
> servicios en producción convendría **RS256**: identity firma con la privada y
> cada servicio valida con la pública — así la clave de firma nunca se reparte.

## 📡 Endpoints

> **Cómo se lee la columna Auth**: `anónimo` = sin token; `ADMIN` = requiere rol
> ADMIN; `usuario` = requiere token (cualquier rol). El contrato completo, con
> los endpoints internos y las reglas transversales, se detalla en esta sección.

### Auth

| Endpoint | Método | Auth | Descripción |
| --- | --- | --- | --- |
| `/api/v1/auth/signup` | POST | anónimo | Registro (Identity) |
| `/api/v1/auth/signin` | POST | anónimo | Login → JWT |
| `/api/v1/auth/external/{provider}` | GET | anónimo | Login externo: Google, GitHub, Microsoft |
| `/api/v1/auth/external-callback` | GET | anónimo | Callback OAuth → JWT |

### Users

| Endpoint | Método | Auth | Descripción |
| --- | --- | --- | --- |
| `/api/v1/users` | GET | ADMIN | Listado con filtros y paginación |
| `/api/v1/users/{id}` | GET | ADMIN | Detalle |
| `/api/v1/users` | POST | ADMIN | Alta de usuario |
| `/api/v1/users/{id}` | PUT | ADMIN | Edición |
| `/api/v1/users/{id}` | DELETE | ADMIN | Baja |
| `/api/v1/users/{id}/avatar` | PATCH | usuario | Avatar (por id) |
| `/api/v1/users/me/profile` | GET | usuario | Mi perfil |
| `/api/v1/users/me/profile` | PUT | usuario | Edito mi perfil |
| `/api/v1/users/me/profile` | DELETE | usuario | Borro mi cuenta |
| `/api/v1/users/me/profile/avatar` | PATCH | usuario | Mi avatar |
| `/api/v1/users/me/feed` | GET | usuario | Feed de actividad (vía Refit a `historical`) |

### Categorías

| Endpoint | Método | Auth | Descripción |
| --- | --- | --- | --- |
| `/api/v1/categorias` | GET | anónimo | Listado (filtros + paginación) |
| `/api/v1/categorias/{id}` | GET | anónimo | Detalle |
| `/api/v1/categorias` | POST | ADMIN | Alta |
| `/api/v1/categorias/{id}` | PUT | ADMIN | Edición (actualiza sus productos embebidos) |
| `/api/v1/categorias/{id}` | DELETE | ADMIN | Baja |

### Proveedores

| Endpoint | Método | Auth | Descripción |
| --- | --- | --- | --- |
| `/api/v1/proveedores` | GET | ADMIN | Listado con filtros |
| `/api/v1/proveedores/{codigo}` | GET | ADMIN | Detalle por código (11 caracteres estilo YouTube) |
| `/api/v1/proveedores` | POST | ADMIN | Alta (si no se envía código, lo genera) |
| `/api/v1/proveedores/{codigo}` | PUT | ADMIN | Edición (el código es la clave) |
| `/api/v1/proveedores/{codigo}` | DELETE | ADMIN | Baja (422 si tiene productos asociados) |

### Productos

| Endpoint | Método | Auth | Descripción |
| --- | --- | --- | --- |
| `/api/v1/productos` | GET | anónimo | Listado — **lee del read model (MongoDB)** |
| `/api/v1/productos/{id}` | GET | anónimo | Detalle — **lee del read model** |
| `/api/v1/productos/categoria/{categoriaId}` | GET | anónimo | Por categoría |
| `/api/v1/productos` | POST | ADMIN | Alta (FK a categorías/proveedores) |
| `/api/v1/productos/{id}` | PUT | ADMIN | Edición |
| `/api/v1/productos/{id}` | DELETE | ADMIN | Baja |
| `/api/v1/productos/{id}/imagen` | PATCH | ADMIN | Cambio de imagen |
| `/api/v1/productos/{id}` | PATCH | ADMIN | Edición parcial |
| `/api/v1/productos/{id}/historial-precios` | GET | anónimo | Histórico (vía Refit a `historical`) |
| `/api/v1/productos/{id}/vista` | POST | usuario | Registrar vista (vía Refit a `historical`) |

### Pedidos (Administrador)

| Endpoint | Método | Auth | Descripción |
| --- | --- | --- | --- |
| `/api/v1/pedidos` | GET | ADMIN | Todos los pedidos |
| `/api/v1/pedidos/paged` | GET | ADMIN | Paginado |
| `/api/v1/pedidos/{id}` | GET | ADMIN | Detalle |
| `/api/v1/pedidos/{id}` | PUT | ADMIN | Edición |
| `/api/v1/pedidos/{id}` | DELETE | ADMIN | Baja |
| `/api/v1/pedidos/{id}/estado` | PUT | ADMIN | Cambio de estado (evento SignalR) |

### Pedidos (Usuario - Mis Pedidos)

| Endpoint | Método | Auth | Descripción |
| --- | --- | --- | --- |
| `/api/v1/pedidos/me` | GET | usuario | Mis pedidos |
| `/api/v1/pedidos/me/paged` | GET | usuario | Mis pedidos paginados |
| `/api/v1/pedidos/me` | POST | usuario | Crear pedido (Refit a catalog: nombre/precio/stock) |
| `/api/v1/pedidos/me/{id}` | GET | usuario | Mi pedido |
| `/api/v1/pedidos/me/{id}` | PUT | usuario | Edito mi pedido |
| `/api/v1/pedidos/me/{id}` | DELETE | usuario | Borro mi pedido |

### Estadísticas

> Las 9 vistas se calculan **desde la proyección local** (`statistics_db`) —
> sin ninguna llamada Refit en runtime. **Solo ADMIN**.

| Endpoint | Método | Auth | Descripción |
| --- | --- | --- | --- |
| `/api/v1/estadisticas/resumen` | GET | ADMIN | Resumen general |
| `/api/v1/estadisticas/ventas` | GET | ADMIN | Serie temporal (`agrupar=dia\|semana\|mes`) |
| `/api/v1/estadisticas/productos-mas-vendidos` | GET | ADMIN | Ranking (`orden=unidades\|recaudacion`) |
| `/api/v1/estadisticas/categorias` | GET | ADMIN | Rendimiento por categoría |
| `/api/v1/estadisticas/proveedores` | GET | ADMIN | Rendimiento por proveedor |
| `/api/v1/estadisticas/estados` | GET | ADMIN | Embudo de estados |
| `/api/v1/estadisticas/clientes` | GET | ADMIN | Clientes con más gasto |
| `/api/v1/estadisticas/inventario` | GET | ADMIN | Valor del stock y agotados |
| `/api/v1/estadisticas/precios` | GET | ADMIN | Histórico de precios (desde su copia) |

### Backup

> El **export** lee su copia (`backup_db`) y el **import** escribe en los
> endpoints internos de catalog (upsert por clave, validación y
> re-sincronización de secuencias los hace el dueño). `dryRun` no escribe: solo
> cuenta. Errores de fila que no abortan la operación.

| Endpoint | Método | Auth | Descripción |
| --- | --- | --- | --- |
| `/api/v1/backup/export` | GET | ADMIN | Descarga (`formato=zip\|json\|csv`, `entidades`, `incluirBorrados`) |
| `/api/v1/backup/import` | POST | ADMIN | Importación multipart (`dryRun`, `formato`) + informe |
| `/api/v1/backup/formatos` | GET | ADMIN | Catálogo de formatos, límites y reglas |

### Storage (Archivos)

| Endpoint | Método | Auth | Descripción |
| --- | --- | --- | --- |
| `/storage/{**path}` | GET | anónimo | Sirve ficheros (imágenes) |
| `/images/{**path}` | GET | anónimo | Imágenes estáticas subidas |

### GraphQL

| Endpoint | Método | Descripción |
| --- | --- | --- |
| `/graphql` | POST | Queries (productos, categorías, pedidos) y mutations de producto (ADMIN) |
| `/graphql` | GET | Playground (GraphiQL) |

**Queries disponibles:**

```graphql
# Productos y categorías (desde graphql_db — proyección local)
productos · producto(id) · productosPaged(page, size)
categorias · categoria(id) · categoriasPaged(page, size)

# Pedidos (desde graphql_db; solo lectura: crear/editar es cosa de REST)
pedidos        # todos → SOLO ADMIN
misPedidos     # los del usuario autenticado (claim JWT)

# Mutations (requieren rol ADMIN; escriben vía REST en el dueño)
createProducto(input) · updateProducto(id, input) · deleteProducto(id)
```

> ⚠️ Los pedidos **solo se leen** por GraphQL. Crear, actualizar y cancelar es
> cosa de REST (`/api/v1/pedidos...`). Los errores de negocio de catalog se
> reenvían tal cual al array `errors` de GraphQL, con el mismo texto que daría
> REST.

### Tiempo real (SignalR)

| Endpoint | Auth | Propietario | Eventos |
| --- | --- | --- | --- |
| `/hubs/productos` | broadcast | **catalog** | ProductoCreado, ProductoActualizado, ProductoEliminado |
| `/hubs/pedidos` | JWT (grupos `user-{id}` y `admins`) | **orders** | PedidoCreado, PedidoActualizado, PedidoEliminado |

- El navegador se conecta **al gateway** (`ws://localhost:5000/hubs/...`): YARP hace de proxy del WebSocket (incluida la negociación `/negotiate`).
- La autenticación la resuelve el **hub dueño** con el mismo JWT (`accessTokenFactory()` en el cliente).
- **Los WebSockets puros `/ws/*` del monolito NO se replican** (decisión del proyecto: solo SignalR).

### Endpoints internos (servicio ↔ servicio)

> Solo red interna; **no se publican en el gateway** (R7). El cliente nunca los usa. Incluyen las **rutas de instantánea** que usan los backfills de la Fase B (sin JWT: en el arranque no hay petición de la que reenviarlo).

| Método | Ruta | Consumidor | Acción |
| --- | --- | --- | --- |
| GET | `/internal/users/{id}` (identity) | orders | Existe y no está borrado (404 → pedido rechazado) |
| GET | `/internal/users/activos` (identity) | catalog, **statistics** | Usuarios activos (reporte semanal y backfill) |
| GET | `/internal/pedidos` (orders) | **graphql, statistics** | Instantánea de pedidos para el backfill de sus proyecciones |
| GET | `/internal/proveedores` (catalog) | **statistics, backup** | Snapshot de proveedores sin JWT; con `?isDeleted=true` devuelve también los borrados |
| POST | `/internal/productos/{id}/stock/decremento` (catalog) | orders | Descuento atómico con validación (204/404/422) |
| POST | `/api/catalog/internal/{productos,categorias,proveedores}/import` (catalog) | backup | Upsert por clave con IDs explícitos |
| POST | `/internal/storage/files` (storage) | catalog | Guarda imágenes (el **borrado** va por el bus) |
| GET · POST | `/internal/historial/*` (historical) | catalog, identity, **statistics** | Serie de precios (backfill), feed y escritura de vistas/precios |

> 🎓 **Cambio respecto al monolito**: `POST /internal/emails` y `DELETE /internal/storage/files` **ya no existen** — sus operaciones viajan por el bus (`enviar-email`, `borrar-archivo`). Regla aplicada: *si hace falta la respuesta → REST; si solo hace falta que pase algo → bus*.

## 🐳 Despliegue y configuración por entornos

**Desarrollo local**: `docker-compose.local.yml` (BDs + RabbitMQ + utilidades de inspección); los servicios .NET corren en la máquina con `dotnet run`.

**Producción**: `docker-compose.prod.yml` — 10 Dockerfiles multi-stage, una red interna y **solo el gateway publicando el puerto 5000**; las bases de datos y RabbitMQ escuchan en la red interna (el management UI de RabbitMQ **no** se publica). Los secretos (JWT, SMTP, OAuth, credenciales del broker) viajan de `.env` a variables de entorno del compose, **nunca** en el repositorio ni en los `appsettings`.

| Pieza | Rol |
| --- | --- |
| `appsettings.Production.json` | Topología Docker **sin secretos** (solo lo carga Production) |
| `.env` | Secretos → variables de entorno (`Jwt__*` idénticos en todos los servicios) |
| `.env.example` | Plantilla de producción |
| `.env.development` | Variables para desarrollo local |
| `Dockerfile` (×10) | Build multi-stage por servicio, **contexto = raíz del proyecto** (comparte `Directory.Packages.props`) |

## 👥 Usuarios Demo

| Usuario | Email | Password | Rol |
| --- | --- | --- | --- |
| admin | admin@tienda.com | `Admin123!` | ADMIN |
| userdaw | userdaw@tienda.com | `Userdaw123!` | USER |

**Nota:** credenciales **unificadas** definidas en `SeedCredentials.cs` (la misma fuente para el seeder, el mensaje de arranque y los tests) y cumplen la política de Identity (≥8, mayúscula y dígito). Cada servicio siembra su BD al arrancar.

**Login externo OAuth 2.0:** también puedes iniciar sesión con Google, GitHub o Microsoft (`/api/v1/auth/external/{provider}`), activando cada proveedor en configuración con sus `ClientId`/`Secret` (user-secrets o variables de entorno, nunca en `appsettings.json`).

## 📝 Licencia

Este proyecto es un ejemplo educativo con fines didácticos.

## 👨‍💻 Autor

Codificado con :sparkling_heart: por [José Luis González Sánchez](https://joseluisgs.dev)

[![GitHub](https://img.shields.io/github/followers/joseluisgs?style=social)](https://github.com/joseluisgs)
[![GitHub](https://img.shields.io/github/stars/joseluisgs?style=social)](https://github.com/joseluisgs)

### Contacto

<p>
    <a href="https://joseluisgs.dev/" target="_blank">
        <img loading="lazy" src="https://raw.githubusercontent.com/joseluisgs/joseluisgs/master/images/social-icons/favicon.png" height="32">
    </a>&nbsp;
    <a href="https://github.com/joseluisgs" target="_blank">
        <img loading="lazy" src="https://raw.githubusercontent.com/joseluisgs/joseluisgs/master/images/social-icons/github.svg" height="32">
    </a>&nbsp;
    <a href="https://www.linkedin.com/in/JoseLuisGSDev" target="_blank">
        <img loading="lazy" src="https://raw.githubusercontent.com/joseluisgs/joseluisgs/master/images/social-icons/linkedin.png" height="32">
    </a>&nbsp;
    <a href="https://www.youtube.com/@joseluisgs" target="_blank">
        <img loading="lazy" src="https://raw.githubusercontent.com/joseluisgs/joseluisgs/master/images/social-icons/youtube.png" height="32">
    </a>&nbsp;
    <a href="https://x.com/JoseLuisGSDev" target="_blank">
        <img loading="lazy" src="https://raw.githubusercontent.com/joseluisgs/joseluisgs/master/images/social-icons/twitter.png" height="32">
    </a>&nbsp;
    <a href="https://www.instagram.com/joseluisgs.dev/" target="_blank">
        <img loading="lazy" src="https://raw.githubusercontent.com/joseluisgs/joseluisgs/master/images/social-icons/instagram.png" height="32">
    </a>
</p>

## Licencia de uso

Este repositorio está licenciado bajo **Creative Commons**. Por favor si compartes, usas o modifica este proyecto cita a su autor.

<a rel="license" href="https://creativecommons.org/licenses/by-nc-sa/4.0/deed.es"><img alt="Licencia de Creative Commons" style="border-width:0" src="https://i.creativecommons.org/l/by-nc-sa/4.0/88x31.png" /></a>
