using TiendaApi.Api.Dtos.Categorias;
using TiendaApi.Api.Dtos.Common;
using TiendaApi.Api.Dtos.Pedidos;
using TiendaApi.Api.Dtos.Productos;

namespace TiendaApi.Api.Projections;

/// <summary>
///     Contrato de LECTURA de las proyecciones de GraphQL (Fase B · B1).
///     �O Es la contraparte de <c>ICatalogApi</c>: antes GraphQL preguntaba por
///     REST a catalog, ahora lee su propia copia. Interfaz (y no clase concreta)
///     porque es lo que se mockea en los tests de las queries y porque el BFF
///     podrá cambiar de dónde lee sin tocar el esquema GraphQL.
/// </summary>
public interface IProyeccionRepository {
    /// <summary>Lista paginada de productos (página base 0, como el REST que sustituye).</summary>
    /// <param name="page">Índice de página base 0.</param>
    /// <param name="pageSize">Elementos por página.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Página con el total para la paginación.</returns>
    Task<PagedResult<ProductoDto>> GetProductosAsync(int page, int pageSize,
        CancellationToken cancellationToken = default);

    /// <summary>Producto por id (null si no existe o está borrado lógicamente).</summary>
    /// <param name="id">Id espejo de catalog.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>DTO o null.</returns>
    Task<ProductoDto?> GetProductoAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>Lista paginada de categorías (página base 0).</summary>
    /// <param name="page">Índice de página base 0.</param>
    /// <param name="pageSize">Elementos por página.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Página con el total para la paginación.</returns>
    Task<PagedResult<CategoriaDto>> GetCategoriasAsync(int page, int pageSize,
        CancellationToken cancellationToken = default);

    /// <summary>Categoría por id (null si no existe o está borrada).</summary>
    /// <param name="id">Id espejo de catalog.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>DTO o null.</returns>
    Task<CategoriaDto?> GetCategoriaAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>Todos los pedidos visibles (query <c>pedidos</c>, rol admin).</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Lista de pedidos (B2).</returns>
    Task<IReadOnlyList<PedidoDto>> GetPedidosAsync(CancellationToken cancellationToken = default);

    /// <summary>Pedidos de un usuario (query <c>misPedidos</c>).</summary>
    /// <param name="userId">Usuario autenticado.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Solo los pedidos de ese usuario (B2).</returns>
    Task<IReadOnlyList<PedidoDto>> GetMisPedidosAsync(long userId, CancellationToken cancellationToken = default);
}
