# TiendaDawApi-Messaging-RabbitMQ-NetCore

Ejemplo de Apis en Microservicios para 2DAW Desarrollo Web en Entornos Servidor. Implementación de comandos y eventos con RabbitMQ y MassTransit en C#/.NET

## Índice

- [Estado](#estado)
- [Stack](#stack)
- [Estructura](#estructura)
- [Puesta en marcha](#puesta-en-marcha)
- [Tests](#tests)

## Estado

**En desarrollo.** El proyecto parte del código de
`TiendaDawApi-MicroServices-ApiGateway-NetCore` (9 microservicios + API Gateway)
y migrará la comunicación **fire-and-forget** entre servicios —emails, borrado de
archivos, histórico de precios— de REST/Refit a **mensajería asíncrona** con
RabbitMQ + MassTransit y outbox transaccional.

Las lecturas síncronas (queries) y el gateway **siguen en REST**: no cambia la
API pública ni las suites E2E.

## Stack

- **C# / .NET** — versiones centralizadas en `Directory.Packages.props`
- **RabbitMQ** (broker) + **MassTransit** (framework de mensajería)
- Gateway **YARP** · **Refit + Polly** para las llamadas síncronas entre servicios
- **PostgreSQL**, **MongoDB** y **Cassandra** (una base de datos por servicio)

## Estructura

```
Gateway/               API Gateway (YARP) - única puerta pública
Services/              9 microservicios (<Servicio> + <Servicio>.Tests)
BuildingBlocks/        Capa compartida: JWT, resiliencia Refit, mensajería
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
servicios no exponen puertos al exterior, solo el gateway.

## Tests

- **Suites unit/integración**: `dotnet test TiendaApi.slnx`
  (incluye tests de integración con Testcontainers).
- **E2E**: 4 suites contra el gateway en `:5000` — Automation (Node), Newman
  (Postman), Bruno local y Bruno Docker. Requiere la API completa y las BDs
  limpias (`.\Reset-Database.ps1`).
