using Refit;

namespace TiendaApi.Api.Services.Orders;

/// <summary>
///     Contrato Refit del microservicio <b>orders</b> (R7) para statistics.
///     🎓 <b>Fase B · slice pedidos y usuarios</b>: las vistas ya NO leen los
///     pedidos por Refit en cada cálculo — se leen de la proyección local
///     <c>statistics_db</c>. Lo único que queda es la <b>instantánea</b> de
///     arranque, que se importa por la ruta interna (sin JWT) cuando la copia
///     está vacía: mismo patrón que el backfill de graphql (B2).
/// </summary>
public interface IOrdersApi {
    /// <summary>
    ///     Instantánea de pedidos para el backfill de la proyección.
    ///     🎓 Ruta <c>/internal/pedidos</c>: solo red interna, sin token — la
    ///     pública exige ADMIN y en el arranque no hay petición de la que
    ///     reenviar el JWT (hallazgo medido en B3).
    /// </summary>
    [Get("/internal/pedidos")]
    Task<List<PedidoSnapshot>> GetPedidosSnapshotAsync();
}

/// <summary>Campos de pedido que usa el cálculo de estadísticas.</summary>
public sealed record PedidoSnapshot(
    string Id,
    long UserId,
    List<PedidoItemSnapshot> Items,
    decimal Total,
    string Estado,
    bool IsDeleted,
    DateTime CreatedAt);

/// <summary>Campos de línea de pedido (producto congelado al comprar).</summary>
public sealed record PedidoItemSnapshot(long ProductoId, string NombreProducto, int Cantidad, decimal Precio);
