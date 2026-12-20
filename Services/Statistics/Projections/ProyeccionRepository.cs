using Microsoft.EntityFrameworkCore;
using MongoDB.Bson;
using TiendaApi.Api.Data;
using TiendaApi.Api.Models;

namespace TiendaApi.Api.Projections;

/// <summary>
///     Lado de LECTURA de las proyecciones de Statistics (Fase B · B3-B4).
///     🎓 Sustituye los <c>Task.WhenAll</c> de Refit contra catalog, orders e
///     identity que hacía el servicio: statistics consulta su propia
///     <c>statistics_db</c> en vez de pedírselo a los dueños en cada vista.
///     🎓 Se filtra <c>!IsDeleted</c> en TODAS las listas: el dueño marca el
///     borrado lógico en sus eventos y aquí simplemente deja de aparecer —
///     el mismo contrato que tenían los listados públicos por Refit.
///     🎓 Consultas en solo lectura (<c>AsNoTracking</c>): no se escribe nada
///     por aquí; las filas las mueve el consumidor del bus.
/// </summary>
public class ProyeccionRepository(ProyeccionDbContext dbContext) : IProyeccionRepository {
    /// <inheritdoc />
    public async Task<CatalogoProyecciones> GetCatalogosAsync(
        CancellationToken cancellationToken = default) {
        // Consultas en secuencia sobre el MISMO contexto: al ser local
        // (milisegundos) no hace falta paralelizar, y así no se depende de que
        // EF Core serialice las operaciones de un DbContext compartido.
        List<ProductoProyeccion> productos = await dbContext.Productos
            .AsNoTracking()
            .Where(p => !p.IsDeleted)
            .OrderBy(p => p.Id)
            .ToListAsync(cancellationToken);

        List<CategoriaProyeccion> categorias = await dbContext.Categorias
            .AsNoTracking()
            .Where(c => !c.IsDeleted)
            .OrderBy(c => c.Id)
            .ToListAsync(cancellationToken);

        List<ProveedorProyeccion> proveedores = await dbContext.Proveedores
            .AsNoTracking()
            .Where(p => !p.IsDeleted)
            .OrderBy(p => p.Codigo)
            .ToListAsync(cancellationToken);

        List<UsuarioProyeccion> usuarios = await dbContext.Usuarios
            .AsNoTracking()
            .Where(u => !u.IsDeleted)
            .OrderBy(u => u.Id)
            .ToListAsync(cancellationToken);

        return new CatalogoProyecciones(
            productos.Select(A.D).ToList(),
            categorias.Select(A.D).ToList(),
            proveedores.Select(A.D).ToList(),
            usuarios.Select(u => new UsuarioProyectado(u.Id, u.UserName, u.CreatedAt)).ToList());
    }

    /// <inheritdoc />
    public async Task<List<Pedido>> GetPedidosAsync(CancellationToken cancellationToken = default) {
        // Incluye las líneas (la calculadora las recorre para unidades y
        // rankings) y devuelve los VISIBLES — la calculadora excluye los
        // borrados igual, pero el listado público de orders tampoco los daba.
        List<PedidoProyeccion> pedidos = await dbContext.Pedidos
            .AsNoTracking()
            .Include(p => p.Items)
            .Where(p => !p.IsDeleted)
            .OrderByDescending(p => p.CreatedAt)
            .ToListAsync(cancellationToken);

        return pedidos.Select(A.D).ToList();
    }

    /// <inheritdoc />
    public async Task<List<PuntoSerie>> GetPreciosAsync(long productoId, DateTime? desde, DateTime? hasta,
        int limit, CancellationToken cancellationToken = default) {
        // Mismos criterios que la ruta interna de historical: rango sobre la
        // clustering key, orden descendente (más reciente primero) y techo de
        // puntos — la calculadora ordena ascendente por su cuenta.
        IQueryable<PrecioProyeccion> query = dbContext.Precios
            .AsNoTracking()
            .Where(p => p.ProductoId == productoId);

        if (desde.HasValue) {
            query = query.Where(p => p.Fecha >= desde.Value);
        }

        if (hasta.HasValue) {
            query = query.Where(p => p.Fecha <= hasta.Value);
        }

        List<PrecioProyeccion> puntos = await query
            .OrderByDescending(p => p.Fecha)
            .Take(limit)
            .ToListAsync(cancellationToken);

        return puntos.Select(p => new PuntoSerie(p.Fecha, p.Precio)).ToList();
    }

    /// <inheritdoc />
    public Task<int> CountProductosBorradosAsync(CancellationToken cancellationToken = default) {
        return dbContext.Productos
            .CountAsync(p => p.IsDeleted, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<bool> ExisteProductoAsync(long id, CancellationToken cancellationToken = default) {
        // Mismo criterio que el listado público de catalog: un borrado lógico
        // no existe para el consumidor → la vista de precios responde 404.
        return await dbContext.Productos
            .AnyAsync(p => p.Id == id && !p.IsDeleted, cancellationToken);
    }

    /// <summary>
    ///     Mapeos fila de proyección → modelo de dominio.
    ///     🎓 Es el MISMO mapeo que hacía el servicio sobre los snapshots de
    ///     Refit: el <c>EstadisticasCalculator</c> recibe idénticos modelos y
    ///     sus números no cambian ni una coma.
    /// </summary>
    private static class A {
        /// <summary>Fila de producto → modelo de dominio.</summary>
        public static Producto D(ProductoProyeccion f) {
            return new Producto {
                Id = f.Id,
                Nombre = f.Nombre,
                Precio = f.Precio,
                Stock = f.Stock,
                CategoriaId = f.CategoriaId,
                ProveedorId = f.ProveedorCodigo,
                IsDeleted = f.IsDeleted,
                CreatedAt = f.CreatedAt,
                UpdatedAt = f.UpdatedAt
            };
        }

        /// <summary>Fila de categoría → modelo de dominio.</summary>
        public static Categoria D(CategoriaProyeccion f) {
            return new Categoria {
                Id = f.Id,
                Nombre = f.Nombre,
                IsDeleted = f.IsDeleted,
                CreatedAt = f.CreatedAt,
                UpdatedAt = f.UpdatedAt
            };
        }

        /// <summary>Fila de proveedor → modelo de dominio.</summary>
        public static Proveedor D(ProveedorProyeccion f) {
            return new Proveedor {
                Codigo = f.Codigo,
                Nombre = f.Nombre,
                IsDeleted = f.IsDeleted,
                CreatedAt = f.CreatedAt,
                UpdatedAt = f.UpdatedAt
            };
        }

        /// <summary>Fila de pedido → modelo de dominio (el de siempre).</summary>
        public static Pedido D(PedidoProyeccion f) {
            return new Pedido {
                Id = ObjectId.TryParse(f.Id, out ObjectId oid) ? oid : ObjectId.GenerateNewId(),
                UserId = f.UserId,
                Items = f.Items.Select(i => new PedidoItem {
                    ProductoId = i.ProductoId,
                    NombreProducto = i.NombreProducto,
                    Cantidad = i.Cantidad,
                    Precio = i.Precio,
                    Subtotal = i.Precio * i.Cantidad
                }).ToList(),
                Total = f.Total,
                Estado = f.Estado,
                IsDeleted = f.IsDeleted,
                CreatedAt = f.CreatedAt,
                UpdatedAt = f.UpdatedAt
            };
        }
    }
}
