using Microsoft.EntityFrameworkCore;
using TiendaApi.Api.Data;
using TiendaApi.Api.Models;

namespace TiendaApi.Api.Projections;

/// <summary>
///     Lado de LECTURA de las proyecciones de Statistics (Fase B · B3).
///     🎓 Sustituye a los tres <c>Task.WhenAll</c> de Refit contra catalog que
///     hacía <c>CargarCatalogosAsync</c>: statistics consulta su propia
///     <c>statistics_db</c> en vez de pedírselo al dueño en cada vista.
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
        // Tres consultas en secuencia sobre el MISMO contexto: al ser local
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

        return new CatalogoProyecciones(
            productos.Select(A.D).ToList(),
            categorias.Select(A.D).ToList(),
            proveedores.Select(A.D).ToList());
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
    }
}
