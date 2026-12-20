using TiendaApi.Api.Models;

namespace TiendaApi.Api.Projections;

/// <summary>
///     Contrato de LECTURA de las proyecciones de Statistics (Fase B · B3-B4).
///     🎓 Es la contraparte de los clients Refit: antes statistics pedía
///     catálogos, pedidos y usuarios por Refit en cada cálculo, ahora lee sus
///     propias copias en <c>statistics_db</c>. Interfaz (y no clase concreta)
///     porque es lo que se mockea en los tests del servicio.
///     🎓 Sigue por Refit SOLO el histórico de precios (historical es
///     consumidor de eventos, no publica — será su slice cuando toque).
/// </summary>
public interface IProyeccionRepository {
    /// <summary>
    ///     Las cuatro fuentes que cruzan las vistas (productos, categorías,
    ///     proveedores y usuarios) VISIBLES: el equivalente a los listados que
    ///     se pedían por Refit.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Las cuatro listas ya convertidas a modelos de dominio.</returns>
    Task<CatalogoProyecciones> GetCatalogosAsync(CancellationToken cancellationToken = default);

    /// <summary>
    ///     Todos los pedidos visibles, mapeados a los modelos de dominio.
    ///     🎓 Antes era <c>GET /api/v1/pedidos</c> por Refit en cada vista;
    ///     la calculadora acota el rango en memoria (mismo resultado numérico).
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Los pedidos de la copia local.</returns>
    Task<List<Pedido>> GetPedidosAsync(CancellationToken cancellationToken = default);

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

    /// <summary>
    ///     Serie de precios de un producto desde la copia local (slice del
    ///     histórico).
    ///     🎓 Sustituye a <c>GET /internal/historial/productos/{id}</c> por Refit:
    ///     mismos criterios — puntos DEL RANGO (desde/hasta), del más reciente al
    ///     más antiguo y con el mismo techo de <c>limit</c> que la fuente.
    /// </summary>
    /// <param name="productoId">Producto (parte de la clave).</param>
    /// <param name="desde">Fecha mínima opcional.</param>
    /// <param name="hasta">Fecha máxima opcional.</param>
    /// <param name="limit">Máximo de puntos (la vista usa 200).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Puntos de la copia local.</returns>
    Task<List<PuntoSerie>> GetPreciosAsync(long productoId, DateTime? desde, DateTime? hasta, int limit,
        CancellationToken cancellationToken = default);
}

/// <summary>
///     Las cuatro listas que cruzan las vistas de estadísticas, ya como
///     modelos de dominio (el <c>EstadisticasCalculator</c> no cambia).
/// </summary>
/// <param name="Productos">Productos activos.</param>
/// <param name="Categorias">Categorías activas.</param>
/// <param name="Proveedores">Proveedores activos.</param>
/// <param name="Usuarios">Usuarios visibles (slice pedidos y usuarios).</param>
public sealed record CatalogoProyecciones(
    IReadOnlyList<Producto> Productos,
    IReadOnlyList<Categoria> Categorias,
    IReadOnlyList<Proveedor> Proveedores,
    IReadOnlyList<UsuarioProyectado> Usuarios);

/// <summary>
///     Usuario de la copia local en el formato que usa el cálculo.
///     🎓 Sin modelo de dominio propio en statistics: solo se necesitan la
///     clave, el nombre y el alta (mismos campos que el viejo
///     <c>UsuarioSnapshot</c> de Refit).
/// </summary>
/// <param name="Id">Clave espejo de identity.</param>
/// <param name="UserName">Nombre de usuario.</param>
/// <param name="CreatedAt">Alta de la cuenta (UTC).</param>
public sealed record UsuarioProyectado(long Id, string UserName, DateTime CreatedAt);

/// <summary>
///     Un punto de la serie de precios desde la copia local.
///     🎓 Mismos campos que el <c>HistorialPrecioDto</c> que devolvía Refit —
///     la vista los redondea igual que antes.
/// </summary>
/// <param name="Fecha">Instante del punto (UTC).</param>
/// <param name="Precio">Precio en ese instante.</param>
public sealed record PuntoSerie(DateTime Fecha, decimal Precio);
