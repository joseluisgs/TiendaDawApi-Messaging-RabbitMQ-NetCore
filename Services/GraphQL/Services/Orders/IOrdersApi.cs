using Refit;
using TiendaApi.Api.Dtos.Pedidos;

namespace TiendaApi.Api.Services.Orders;

/// <summary>
///     Contrato Refit del microservicio <b>orders</b> (R7) para el BFF GraphQL.
///     🎓 <b>Fase B · B2</b>: las queries de GraphQL (pedidos y misPedidos) ya no
///     pasan por aquí — se leen de la proyección local. Lo único que queda es la
///     <b>instantánea</b> de arranque, que se importa por la ruta interna (sin
///     JWT) cuando la proyección está vacía.
/// </summary>
public interface IOrdersApi {
    /// <summary>
    ///     Instantánea de pedidos para el backfill de la proyección (B2).
    ///     🎓 Ruta <c>/internal/pedidos</c>: solo red interna, sin token — la
    ///     misma familia de rutas internas que describen [38] y [39].
    /// </summary>
    [Get("/internal/pedidos")]
    Task<List<PedidoDto>> GetPedidosSnapshotAsync();
}
