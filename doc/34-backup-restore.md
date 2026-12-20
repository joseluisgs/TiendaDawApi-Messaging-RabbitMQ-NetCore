# 32. Backup y Restore

> **Este documento vive en el proyecto original.**
>
> La versión canónica de este tema está en
> [doc/32-backup-restore.md](https://github.com/joseluisgs/TiendaDawApi-NetCore/blob/develop/doc/32-backup-restore.md)
> del repositorio [TiendaDawApi-NetCore](https://github.com/joseluisgs/TiendaDawApi-NetCore).
>
> Esta variante (microservicios + API Gateway) no mantiene una copia propia del
> contenido general: los endpoints, los datos y el comportamiento son los mismos,
> así que se documentan una sola vez. Aquí solo se conservan los documentos
> específicos de esta arquitectura (ver [35 · Arquitectura](35-arquitectura-microservicios.md)).

> **En la arquitectura de microservicios:** el backup es un **microservicio**
> (`Services/Backup`) que desde la Fase B (B4) **exporta desde su propia copia**
> (`backup_db`, alimentada por los eventos de catalog) en vez de recorrer las
> rutas públicas en cada descarga; el **import** sigue escribiendo en los
> endpoints internos de catalog (el dueño valida y hace el upsert). Mismos
> formatos, `dryRun` y reglas que aquí. Ver [35 §35.3](35-arquitectura-microservicios.md)
> y [39 §39.13.4](39-mensajeria-rabbitmq-masstransit.md).
