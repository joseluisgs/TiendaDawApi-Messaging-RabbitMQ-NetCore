# 31. Estadísticas: Cálculo al Vuelo

> **Este documento vive en el proyecto original.**
>
> La versión canónica de este tema está en
> [doc/31-estadisticas.md](https://github.com/joseluisgs/TiendaDawApi-NetCore/blob/develop/doc/31-estadisticas.md)
> del repositorio [TiendaDawApi-NetCore](https://github.com/joseluisgs/TiendaDawApi-NetCore).
>
> Esta variante (microservicios + API Gateway) no mantiene una copia propia del
> contenido general: los endpoints, los datos y el comportamiento son los mismos,
> así que se documentan una sola vez. Aquí solo se conservan los documentos
> específicos de esta arquitectura (ver [35 · Arquitectura](35-arquitectura-microservicios.md)).

> **En la arquitectura de microservicios:** las estadísticas son un
> **microservicio** (`Services/Statistics`) que desde la Fase B lee **todo** de
> su propia proyección (`statistics_db`: catálogo, pedidos, usuarios y series
> de precios) — **sin llamadas Refit en runtime**; los clients Refit solo quedan
> para los backfills de arranque. Los cálculos aquí documentados son
> **idénticos**. Ver [35 §35.3](35-arquitectura-microservicios.md) y
> [39 §39.13](39-mensajeria-rabbitmq-masstransit.md).
