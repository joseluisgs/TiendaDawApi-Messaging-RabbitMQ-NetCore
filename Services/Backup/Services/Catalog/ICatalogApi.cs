using Refit;
using TiendaApi.Api.Dtos.Backup;
using TiendaApi.Api.Dtos.Categorias;
using TiendaApi.Api.Dtos.Common;
using TiendaApi.Api.Dtos.Productos;
using TiendaApi.Api.Dtos.Proveedores;

namespace TiendaApi.Api.Services.Catalog;

/// <summary>
///     Contrato Refit del microservicio <b>catalog</b> (R7) para el backup.
///     🎓 Desde la Fase B (B4) el <b>export</b> NO usa este contrato: lee su
///     copia local (<c>backup_db</c>). Quedan dos usos: el <b>backfill</b>
///     (instantánea al arrancar, por las rutas públicas —anonimas— y la ruta
///     interna de proveedores, que exige ADMIN en público: hallazgo de B3) y el
///     <b>import</b>, que ESCRIBE en los endpoints internos de catalog — el
///     upsert por clave, la validación de FKs y la re-sincronización de
///     secuencias los hace el dueño, no este servicio.
///     Los métodos de import devuelven <see cref="HttpResponseMessage" /> para poder
///     leer el código: 201 (creado) · 200 (actualizado) · 204 (sin cambios) son la
///     información que necesita el informe.
/// </summary>
public interface ICatalogApi {
    // ── Backfill (rutas públicas paginadas, anónimas) ───────────────────

    /// <summary>Página de categorías.</summary>
    /// <param name="page">Página base 0.</param>
    /// <param name="size">Tamaño (máx. 100).</param>
    [Get("/api/v1/categorias")]
    Task<PagedResult<CategoriaDto>> GetCategoriasAsync([Query] int page, [Query] int size);

    /// <summary>Página de categorías borradas (para incluirBorrados).</summary>
    /// <param name="page">Página base 0.</param>
    /// <param name="size">Tamaño.</param>
    /// <param name="isDeleted">true para pedir solo las borradas.</param>
    [Get("/api/v1/categorias")]
    Task<PagedResult<CategoriaDto>> GetCategoriasBorradasAsync([Query] int page, [Query] int size,
        [Query] bool isDeleted);

    /// <summary>Página de productos.</summary>
    /// <param name="page">Página base 0.</param>
    /// <param name="size">Tamaño.</param>
    [Get("/api/v1/productos")]
    Task<PagedResult<ProductoDto>> GetProductosAsync([Query] int page, [Query] int size);

    /// <summary>Página de productos borrados (para incluirBorrados).</summary>
    /// <param name="page">Página base 0.</param>
    /// <param name="size">Tamaño.</param>
    /// <param name="isDeleted">true para pedir solo los borrados.</param>
    [Get("/api/v1/productos")]
    Task<PagedResult<ProductoDto>>
        GetProductosBorradosAsync([Query] int page, [Query] int size, [Query] bool isDeleted);

    // ── Backfill de proveedores (rutas internas, R7) ───────────────────

    /// <summary>
    ///     Snapshot COMPLETO de proveedores visibles (rutas internas, R7): lo
    ///     usa el backfill. 🎓 El listado público exige ADMIN y en el arranque
    ///     no hay JWT que reenviar (hallazgo medido en B3).
    /// </summary>
    /// <returns>La lista entera (el filtro global excluye los borrados).</returns>
    [Get("/internal/proveedores")]
    Task<List<ProveedorDto>> GetProveedoresSnapshotAsync();

    /// <summary>
    ///     Snapshot de proveedores BORRADOS para el backfill (B4): el export
    ///     con <c>incluirBorrados</c> los necesita y el listado público exige
    ///     ADMIN — misma ruta interna con el filtro del dueño.
    /// </summary>
    /// <returns>Los borrados lógicos.</returns>
    [Get("/internal/proveedores")]
    Task<List<ProveedorDto>> GetProveedoresBorradosSnapshotAsync([Query] bool isDeleted = true);

    // ── Import (rutas internas, R7: no pasan por el gateway) ────────────

    /// <summary>Importa una categoría (upsert por id). 201 · 200 · 204 · 400.</summary>
    /// <param name="fila">Fila del backup.</param>
    [Post("/api/catalog/internal/categorias/import")]
    Task<HttpResponseMessage> ImportCategoriaAsync([Body] ImportCategoriaDto fila);

    /// <summary>Importa un proveedor (upsert por código). 201 · 200 · 204 · 400.</summary>
    /// <param name="fila">Fila del backup.</param>
    [Post("/api/catalog/internal/proveedores/import")]
    Task<HttpResponseMessage> ImportProveedorAsync([Body] ImportProveedorDto fila);

    /// <summary>Importa un producto (upsert por id). 201 · 200 · 204 · 400.</summary>
    /// <param name="fila">Fila del backup.</param>
    [Post("/api/catalog/internal/productos/import")]
    Task<HttpResponseMessage> ImportProductoAsync([Body] ImportProductoDto fila);
}
