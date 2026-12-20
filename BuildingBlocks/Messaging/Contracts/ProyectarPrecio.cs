namespace BuildingBlocks.Messaging.Contracts;

/// <summary>
///     Punto de precio de una serie publicado por <b>historical</b> para que
///     <b>statistics</b> mantenga su PROPIA copia de las series (Fase B ·
///     slice del histórico).
///     🎓 <b>Event-carried state transfer</b>: el mensaje lleva el punto completo
///     (producto, precio y el instante en que se registró) para que statistics
///     no tenga que preguntarle a historical en cada consulta de precios.
///     🎓 <b>OJO: este es un append, no un upsert</b> — cada mensaje es una fila
///     NUEVA de la serie. La clave del punto es (ProductoId, Fecha): si el broker
///     entrega dos veces el mismo mensaje, el consumidor detecta la clave y no
///     duplica el punto (idempotencia por clave compuesta, con la cola serial
///     del consumer no hay carreras).
///     🎓 <b>historical publica POR FUERA del outbox</b>: es el único dueño sin
///     base de datos relacional (Cassandra no tiene outbox en MassTransit), así
///     que la publicación es <b>mejor esfuerzo</b> — si el broker está caído, el
///     punto se guarda en la serie igual (el dueño manda) y la copia de
///     statistics queda algo stale hasta el siguiente punto. Misma filosofía
///     degradada que todo lo demás en historical.
/// </summary>
/// <param name="ProductoId">Producto cuyo precio cambió.</param>
/// <param name="Precio">Precio registrado (dinero: <c>decimal</c>).</param>
/// <param name="Fecha">
///     Instante del punto (UTC) — ES la clave junto con <c>ProductoId</c> y el
///     mismo valor que se guarda en Cassandra.
/// </param>
public sealed record ProyectarPrecio(
    long ProductoId,
    decimal Precio,
    DateTime Fecha);
