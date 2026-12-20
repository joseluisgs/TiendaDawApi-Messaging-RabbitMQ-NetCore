using Refit;
using TiendaApi.Api.Dtos.Historial;

namespace TiendaApi.Api.Services.Historial;

/// <summary>
///     Contrato Refit del microservicio <b>historical</b> (rutas internas, R7).
///     🎓 <b>Fase B (slice del histórico)</b>: las vistas ya NO leen la serie por
///     Refit — se lee de la proyección local <c>statistics_db</c>, alimentada por
///     los eventos <c>ProyectarPrecio</c> que historical publica desde este
///     slice. Lo único que queda es la <b>instantánea</b> de arranque (backfill)
///     por la ruta interna de serie.
/// </summary>
public interface IHistorialApi {
    /// <summary>
    ///     Serie histórica de precios de un producto — la usa el **backfill**
    ///     de la proyección (la vista ya lee de su copia local).
    /// </summary>
    /// <param name="productoId">Producto.</param>
    /// <param name="desde">Fecha mínima opcional.</param>
    /// <param name="hasta">Fecha máxima opcional.</param>
    /// <param name="limit">Máximo de puntos (la fuente techo a 200).</param>
    [Get("/internal/historial/productos/{productoId}")]
    Task<List<HistorialPrecioDto>> GetHistorialPreciosAsync(
        long productoId,
        [Query] DateTime? desde,
        [Query] DateTime? hasta,
        [Query] int limit);
}
