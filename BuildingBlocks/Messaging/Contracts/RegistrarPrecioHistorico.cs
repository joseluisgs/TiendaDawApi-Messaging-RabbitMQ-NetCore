namespace BuildingBlocks.Messaging.Contracts;

/// <summary>
///     Evento: un producto ha tenido un cambio de precio y hay que registrarlo
///     en el histórico (Cassandra). Sustituye a
///     <c>historialService.RegistrarPrecioAsync(productoId, precio)</c> (P4).
/// </summary>
public sealed record RegistrarPrecioHistorico(long ProductoId, decimal Precio);
