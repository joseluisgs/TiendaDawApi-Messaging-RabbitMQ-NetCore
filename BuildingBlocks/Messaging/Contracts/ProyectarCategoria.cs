namespace BuildingBlocks.Messaging.Contracts;

/// <summary>
///     Estado completo de una categoría publicado por <b>catalog</b> para que
///     los agregadores mantengan su PROPIA copia (Fase B · proyecciones).
///     🎓 <b>Event-carried state transfer</b>: lleva todos los datos que el
///     consumidor necesita (incluido <c>IsDeleted</c>, el borrado lógico) para
///     no tener que llamar de vuelta a catalog al leer.
///     🎓 El consumidor hace <c>upsert</c> por <c>Id</c>: alta, modificación y
///     borrado lógico son el MISMO mensaje con distinto estado.
/// </summary>
/// <param name="Id">Clave primaria de la categoría.</param>
/// <param name="Nombre">Nombre visible.</param>
/// <param name="Descripcion">Descripción opcional.</param>
/// <param name="IsDeleted">Borrado lógico.</param>
/// <param name="CreatedAt">Alta del registro (UTC).</param>
/// <param name="UpdatedAt">Última modificación (UTC).</param>
public sealed record ProyectarCategoria(
    long Id,
    string Nombre,
    string? Descripcion,
    bool IsDeleted,
    DateTime CreatedAt,
    DateTime UpdatedAt);
