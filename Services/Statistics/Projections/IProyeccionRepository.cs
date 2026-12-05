using TiendaApi.Api.Models;

namespace TiendaApi.Api.Projections;

/// <summary>
///     Contrato de LECTURA de las proyecciones de Statistics (Fase B · B3).
///     🎓 Es la contraparte de <c>ICatalogApi</c>: antes statistics pedía los
///     catálogos completos por Refit en cada cálculo, ahora lee su propia copia
///     en <c>statistics_db</c>. Interfaz (y no clase concreta) porque es lo que
///     se mockea en los tests del servicio.
///     🎓 Los USUARIOS y los PEDIDOS siguen por Refit: identity aún no publica
///     eventos y los de pedidos se migrarán en un slice siguiente.
/// </summary>
public interface IProyeccionRepository {
    /// <summary>
    ///     Catálogo completo VISIBLE (productos, categorías y proveedores activos):
    ///     es el equivalente a los tres listados públicos que se pedían por Refit.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Las tres listas ya convertidas a modelos de dominio.</returns>
    Task<CatalogoProyecciones> GetCatalogosAsync(CancellationToken cancellationToken = default);

    /// <summary>
    ///     Nº de productos borrados lógicamente.
    ///     🎓 Antes se obtenía del <c>TotalCount</c> del listado filtrado de
    ///     catalog; ahora la copia local los guarda marcados y el contador es una
    ///     consulta (mismo número, una sola fuente).
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Conteo de borrados.</returns>
    Task<int> CountProductosBorradosAsync(CancellationToken cancellationToken = default);

    /// <summary>
    ///     ¿Existe el producto <b>activo</b>? (null si no existe o está borrado).
    ///     🎓 Es el espejo del 404 que devolvía el listado público de catalog en
    ///     la vista de precios: un borrado no aparece → 404, igual que antes.
    /// </summary>
    /// <param name="id">Id espejo de catalog.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>true si existe y no está borrado.</returns>
    Task<bool> ExisteProductoAsync(long id, CancellationToken cancellationToken = default);
}

/// <summary>
///     Las tres listas del catálogo que cruzan las vistas de estadísticas,
///     ya como modelos de dominio (el <c>EstadisticasCalculator</c> no cambia).
/// </summary>
/// <param name="Productos">Productos activos.</param>
/// <param name="Categorias">Categorías activas.</param>
/// <param name="Proveedores">Proveedores activos.</param>
public sealed record CatalogoProyecciones(
    IReadOnlyList<Producto> Productos,
    IReadOnlyList<Categoria> Categorias,
    IReadOnlyList<Proveedor> Proveedores);
