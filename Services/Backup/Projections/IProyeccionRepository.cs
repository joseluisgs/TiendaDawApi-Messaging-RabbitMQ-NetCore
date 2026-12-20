using TiendaApi.Api.Dtos.Backup;

namespace TiendaApi.Api.Projections;

/// <summary>
///     Repositorio de LECTURA de la proyección local de backup (Fase B · B4).
///     🎓 Es la contraparte de <c>ICatalogApi</c>: antes el export leía por
///     Refit las rutas públicas de catalog en CADA descarga; ahora lee su
///     propia copia en <c>backup_db</c>. El <c>ICatalogApi</c> se mantiene vivo
///     para el <b>import</b> (escribe en el dueño) y para el backfill.
///     🎓 A diferencia de statistics (que filtra <c>!IsDeleted</c>: su
///     calculadora solo cuenta visibles), aquí el export puede pedir
///     <c>incluirBorrados</c>: el filtro lo decide la llamada.
/// </summary>
public interface IProyeccionRepository {
    /// <summary>
    ///     Catálogos completos de la copia local, en el formato plano del
    ///     backup (<c>Backup*Dto</c>), listos para escribir en el fichero.
    /// </summary>
    /// <param name="incluirBorrados">
    ///     true para incluir también los borrados lógicos (mismo criterio que
    ///     el parámetro del export).
    /// </param>
    /// <returns>Las tres entidades ya mapeadas.</returns>
    Task<CatalogoProyecciones> GetCatalogosAsync(bool incluirBorrados);
}

/// <summary>
///     Catálogos de la copia local ya en el formato plano del backup.
/// </summary>
/// <param name="Categorias">Categorías (activas o todas, según el filtro).</param>
/// <param name="Proveedores">Proveedores (activos o todos, según el filtro).</param>
/// <param name="Productos">Productos (activos o todos, según el filtro).</param>
public record CatalogoProyecciones(
    List<BackupCategoriaDto> Categorias,
    List<BackupProveedorDto> Proveedores,
    List<BackupProductoDto> Productos);
