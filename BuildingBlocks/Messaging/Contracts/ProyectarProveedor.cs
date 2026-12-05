namespace BuildingBlocks.Messaging.Contracts;

/// <summary>
///     Estado completo de un proveedor publicado por <b>catalog</b> para que
///     los agregadores (statistics, backup) mantengan su PROPIA copia
///     (Fase B · proyecciones).
///     🎓 <b>Event-carried state transfer</b>: el consumidor nunca vuelve a
///     preguntarle a catalog: recibe el estado y lo guarda.
///     🎓 La clave natural es <c>Codigo</c> (no hay id numérico en esta
///     entidad); el borrado es lógico (<c>IsDeleted</c>).
/// </summary>
/// <param name="Codigo">Clave natural del proveedor.</param>
/// <param name="Nombre">Nombre comercial.</param>
/// <param name="Descripcion">Descripción opcional.</param>
/// <param name="Contacto">Persona o canal de contacto.</param>
/// <param name="IsDeleted">Borrado lógico.</param>
/// <param name="CreatedAt">Alta del registro (UTC).</param>
/// <param name="UpdatedAt">Última modificación (UTC).</param>
public sealed record ProyectarProveedor(
    string Codigo,
    string Nombre,
    string? Descripcion,
    string? Contacto,
    bool IsDeleted,
    DateTime CreatedAt,
    DateTime UpdatedAt);
