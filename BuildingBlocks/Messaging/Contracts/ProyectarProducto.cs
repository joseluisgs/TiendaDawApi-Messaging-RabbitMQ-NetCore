namespace BuildingBlocks.Messaging.Contracts;

/// <summary>
///     Estado completo de un producto publicado por <b>catalog</b> para que los
///     agregadores (statistics, graphql, backup) mantengan su PROPIA copia
///     (Fase B · proyecciones).
///     🎓 <b>Event-carried state transfer</b>: el mensaje lleva TODOS los datos
///     que el consumidor necesita —incluidos los desnormalizados— para que
///     <b>nunca tenga que llamar de vuelta a catalog</b>. Ese es el intercambio
///     de la fase B: se paga ancho de banda en el mensaje a cambio de romper la
///     dependencia en el momento de leer.
///     🎓 Se publica en TODOS los cambios (alta, modificación y borrado lógico)
///     porque el consumidor hace un <c>upsert</c> por <c>Id</c>: el borrado es
///     simplemente <c>IsDeleted = true</c> (soft-delete), así que no hace falta
///     un evento de tombstone aparte.
///     🎓 Viaja por el OUTBOX del comando que lo publica: si el broker está
///     caído, el mensaje espera en la cola de catalog (P5), igual que los emails.
/// </summary>
/// <param name="Id">Clave primaria del producto en catalog.</param>
/// <param name="Nombre">Nombre comercial.</param>
/// <param name="Descripcion">Descripción larga.</param>
/// <param name="Precio">Dinero: <c>decimal</c> de punta a punta (sin casts).</param>
/// <param name="Stock">Unidades disponibles.</param>
/// <param name="Imagen">URL de la imagen (o la del fichero por defecto).</param>
/// <param name="CategoriaId">Categoría a la que pertenece.</param>
/// <param name="CategoriaNombre">Desnormalizado: el agregador no consulta catalog.</param>
/// <param name="ProveedorCodigo">Código del proveedor; null si no tiene.</param>
/// <param name="ProveedorNombre">Desnormalizado; null si no tiene proveedor.</param>
/// <param name="IsDeleted">Borrado lógico: false = visible en los listados.</param>
/// <param name="CreatedAt">Alta del registro (UTC).</param>
/// <param name="UpdatedAt">Última modificación (UTC).</param>
public sealed record ProyectarProducto(
    long Id,
    string Nombre,
    string Descripcion,
    decimal Precio,
    int Stock,
    string? Imagen,
    long CategoriaId,
    string? CategoriaNombre,
    string? ProveedorCodigo,
    string? ProveedorNombre,
    bool IsDeleted,
    DateTime CreatedAt,
    DateTime UpdatedAt);
