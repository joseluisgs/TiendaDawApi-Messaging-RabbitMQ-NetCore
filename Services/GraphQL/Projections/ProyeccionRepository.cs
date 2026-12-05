using Microsoft.EntityFrameworkCore;
using TiendaApi.Api.Data;
using TiendaApi.Api.Dtos.Categorias;
using TiendaApi.Api.Dtos.Common;
using TiendaApi.Api.Dtos.Pedidos;
using TiendaApi.Api.Dtos.Productos;

namespace TiendaApi.Api.Projections;

/// <summary>
///     Lado de LECTURA de las proyecciones de GraphQL (Fase B · B1).
///     🎓 Sustituye a las llamadas Refit a catalog para productos y categorías:
///     el BFF consulta su propia <c>graphql_db</c> en vez de pedírselo al dueño
///     en cada query. Los pedidos siguen por Refit hasta la fase B2.
///     🎓 El ORDEN es <c>OrderBy(Nombre)</c>, exactamente el del repositorio
///     público de catalog: el contrato de respuesta no cambia y los tests E2E
///     no notan la diferencia (mismo collation, ambos en PostgreSQL).
///     🎓 Se filtra <c>!IsDeleted</c>: el dueño marca el borrado lógico en sus
///     eventos y aquí simplemente deja de aparecer en los listados.
/// </summary>
public class ProyeccionRepository(ProyeccionDbContext dbContext) : IProyeccionRepository {
    /// <summary>Lista paginada de productos (página base 0, como el REST de catalog).</summary>
    public async Task<PagedResult<ProductoDto>> GetProductosAsync(int page, int pageSize,
        CancellationToken cancellationToken = default) {
        IQueryable<ProductoProyeccion> consulta = dbContext.Productos
            .Where(p => !p.IsDeleted)
            .OrderBy(p => p.Nombre);

        List<ProductoProyeccion> items = await consulta
            .Skip(page * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        int total = await dbContext.Productos.CountAsync(p => !p.IsDeleted, cancellationToken);

        return new PagedResult<ProductoDto> {
            Items = items.Select(A.D).ToList(),
            TotalCount = total,
            Page = page,
            PageSize = pageSize
        };
    }

    /// <summary>Producto por id (null si no existe o está borrado lógicamente).</summary>
    public async Task<ProductoDto?> GetProductoAsync(long id,
        CancellationToken cancellationToken = default) {
        ProductoProyeccion? fila = await dbContext.Productos
            .FirstOrDefaultAsync(p => p.Id == id && !p.IsDeleted, cancellationToken);
        return fila is null ? null : A.D(fila);
    }

    /// <summary>Lista paginada de categorías (página base 0, como el REST de catalog).</summary>
    public async Task<PagedResult<CategoriaDto>> GetCategoriasAsync(int page, int pageSize,
        CancellationToken cancellationToken = default) {
        IQueryable<CategoriaProyeccion> consulta = dbContext.Categorias
            .Where(c => !c.IsDeleted)
            .OrderBy(c => c.Nombre);

        List<CategoriaProyeccion> items = await consulta
            .Skip(page * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        int total = await dbContext.Categorias.CountAsync(c => !c.IsDeleted, cancellationToken);

        return new PagedResult<CategoriaDto> {
            Items = items.Select(A.D).ToList(),
            TotalCount = total,
            Page = page,
            PageSize = pageSize
        };
    }

    /// <summary>Categoría por id (null si no existe o está borrada).</summary>
    public async Task<CategoriaDto?> GetCategoriaAsync(long id,
        CancellationToken cancellationToken = default) {
        CategoriaProyeccion? fila = await dbContext.Categorias
            .FirstOrDefaultAsync(c => c.Id == id && !c.IsDeleted, cancellationToken);
        return fila is null ? null : A.D(fila);
    }

    /// <summary>
    ///     Todos los pedidos visibles (B2). El orden es
    ///     <c>CreatedAt DESC</c>, el MISMO que devuelve <c>orders</c> por REST,
    ///     para que la query GraphQL no cambie de resultados al migrar.
    /// </summary>
    public async Task<IReadOnlyList<PedidoDto>> GetPedidosAsync(
        CancellationToken cancellationToken = default) {
        List<PedidoProyeccion> pedidos = await dbContext.Pedidos
            .Where(p => !p.IsDeleted)
            .Include(p => p.Items)
            .OrderByDescending(p => p.CreatedAt)
            .ToListAsync(cancellationToken);

        return pedidos.Select(A.D).ToList();
    }

    /// <summary>
    ///     Pedidos de un usuario concreto (<c>misPedidos</c>, B2): el filtro que
    ///     antes hacía orders con el JWT ahora es una condición sobre la copia
    ///     local — misma semántica, cero llamada de red.
    /// </summary>
    public async Task<IReadOnlyList<PedidoDto>> GetMisPedidosAsync(long userId,
        CancellationToken cancellationToken = default) {
        List<PedidoProyeccion> pedidos = await dbContext.Pedidos
            .Where(p => !p.IsDeleted && p.UserId == userId)
            .Include(p => p.Items)
            .OrderByDescending(p => p.CreatedAt)
            .ToListAsync(cancellationToken);

        return pedidos.Select(A.D).ToList();
    }

    /// <summary>
    ///     De la fila de proyección al MISMO DTO que devolvía catalog por REST:
    ///     el esquema GraphQL no cambia, solo cambia de dónde salen los datos.
    /// </summary>
    private static class A {
        internal static ProductoDto D(ProductoProyeccion p) =>
            new(
                p.Id,
                p.Nombre,
                p.Descripcion,
                p.Precio,
                p.Stock,
                p.Imagen,
                new CategoriaResumenDto(p.CategoriaId, p.CategoriaNombre ?? string.Empty),
                p.ProveedorCodigo is null
                    ? null
                    : new ProveedorResumenDto(p.ProveedorCodigo, p.ProveedorNombre ?? string.Empty),
                p.CreatedAt,
                p.UpdatedAt);

        internal static CategoriaDto D(CategoriaProyeccion c) =>
            new(c.Id, c.Nombre, c.Descripcion, c.CreatedAt, c.UpdatedAt);

        internal static PedidoDto D(PedidoProyeccion p) =>
            new(
                p.Id,
                p.UserId,
                new DestinatarioDto {
                    NombreCompleto = p.DestinatarioNombre ?? string.Empty,
                    Email = p.DestinatarioEmail ?? string.Empty,
                    Telefono = p.DestinatarioTelefono,
                    Direccion = new DireccionDto {
                        Calle = p.DireccionCalle ?? string.Empty,
                        Numero = p.DireccionNumero,
                        Ciudad = p.DireccionCiudad ?? string.Empty,
                        Provincia = p.DireccionProvincia,
                        Pais = p.DireccionPais ?? string.Empty,
                        CodigoPostal = p.DireccionCodigoPostal
                    }
                },
                p.Items
                    .Select(i => new PedidoItemDto(
                        i.ProductoId, i.NombreProducto, i.Cantidad, i.Precio, i.Subtotal))
                    .ToList(),
                p.Total,
                p.Estado,
                p.DireccionEnvio,
                p.CreatedAt);
    }
}
