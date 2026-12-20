using Microsoft.EntityFrameworkCore;
using TiendaApi.Api.Data;
using TiendaApi.Api.Dtos.Backup;

namespace TiendaApi.Api.Projections;

/// <summary>
///     Implementación del repositorio de LECTURA de la proyección de backup.
///     🎓 <c>AsNoTracking</c>: es una copia de solo lectura — el export no
///     escribe aquí (el import escribe en catalog, el dueño).
///     🎓 <b>Orden como el REST de siempre</b>: los listados públicos de
///     catalog devuelven <c>OrderBy(Nombre)</c> y el export anterior recorría
///     primero los activos y después los borrados (dos pasadas concatenadas);
///     aquí se replica con <c>OrderBy(IsDeleted).ThenBy(Nombre)</c> para que el
///     fichero sea el mismo de siempre.
/// </summary>
public class ProyeccionRepository(ProyeccionDbContext context) : IProyeccionRepository {
    /// <inheritdoc />
    public async Task<CatalogoProyecciones> GetCatalogosAsync(bool incluirBorrados) {
        // Sin incluirBorrados se replica el filtro global del dueño (solo
        // visibles); con incluirBorrados se lleva TODO, cada fila marcada con
        // su IsDeleted real.
        IQueryable<CategoriaProyeccion> categoriasQ = context.Categorias.AsNoTracking();
        IQueryable<ProveedorProyeccion> proveedoresQ = context.Proveedores.AsNoTracking();
        IQueryable<ProductoProyeccion> productosQ = context.Productos.AsNoTracking();

        if (!incluirBorrados) {
            categoriasQ = categoriasQ.Where(c => !c.IsDeleted);
            proveedoresQ = proveedoresQ.Where(p => !p.IsDeleted);
            productosQ = productosQ.Where(p => !p.IsDeleted);
        }

        List<CategoriaProyeccion> categorias = await categoriasQ
            .OrderBy(c => c.IsDeleted).ThenBy(c => c.Nombre)
            .ToListAsync();
        List<ProveedorProyeccion> proveedores = await proveedoresQ
            .OrderBy(p => p.IsDeleted).ThenBy(p => p.Nombre)
            .ToListAsync();
        List<ProductoProyeccion> productos = await productosQ
            .OrderBy(p => p.IsDeleted).ThenBy(p => p.Nombre)
            .ToListAsync();

        return new CatalogoProyecciones(
            categorias.Select(Mapear).ToList(),
            proveedores.Select(Mapear).ToList(),
            productos.Select(Mapear).ToList());
    }

    // ── Mapeo fila de la copia → DTO plano del backup ──────────────────
    // 🎓 Mismos valores que el mapeo anterior sobre los snapshots de Refit,
    // con una diferencia medida en B4: el <c>IsDeleted</c> era SIEMPRE false
    // porque los DTOs públicos no lo traían — ahora sale el real de la copia.

    private static BackupCategoriaDto Mapear(CategoriaProyeccion c) {
        return new BackupCategoriaDto(c.Id, c.Nombre, c.Descripcion ?? string.Empty, c.IsDeleted,
            c.CreatedAt, c.UpdatedAt);
    }

    private static BackupProveedorDto Mapear(ProveedorProyeccion p) {
        return new BackupProveedorDto(p.Codigo, p.Nombre, p.Descripcion, p.Contacto, p.IsDeleted,
            p.CreatedAt, p.UpdatedAt);
    }

    private static BackupProductoDto Mapear(ProductoProyeccion p) {
        return new BackupProductoDto(p.Id, p.Nombre, p.Descripcion, p.Precio, p.Stock, p.Imagen,
            p.CategoriaId, p.ProveedorCodigo ?? string.Empty, p.IsDeleted, p.CreatedAt, p.UpdatedAt);
    }
}
