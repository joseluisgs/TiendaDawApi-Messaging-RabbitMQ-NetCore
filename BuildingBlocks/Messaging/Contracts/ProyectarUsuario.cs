namespace BuildingBlocks.Messaging.Contracts;

/// <summary>
///     Estado completo de un usuario publicado por <b>identity</b> para que
///     <b>statistics</b> mantenga su PROPIA copia (Fase B · slice pedidos y
///     usuarios).
///     🎓 <b>Event-carried state transfer</b>: el mensaje lleva los datos que
///     el agregador cruza con los pedidos (ranking de clientes, total de
///     usuarios y altas del periodo) para no tener que preguntarle a identity
///     en cada cálculo.
///     🎓 Se publica en TODOS los puntos de mutación del usuario (alta por
///     signup, alta admin, login externo que crea cuenta, actualización,
///     borrado lógico y avatar) y el consumidor hace un <c>upsert</c> por
///     <c>Id</c>: el borrado es simplemente <c>IsDeleted = true</c> (soft-delete),
///     así que no hace falta un evento de tombstone aparte.
///     🎓 La contraseña NUNCA viaja en el mensaje (ni hash ni texto plano).
///     🎓 Viaja por el OUTBOX del comando que lo publica: si el broker está
///     caído, el mensaje espera en la cola de identity (P5), igual que los
///     emails.
/// </summary>
/// <param name="Id">Clave primaria del usuario en identity.</param>
/// <param name="UserName">Nombre de usuario (la clave del ranking de clientes).</param>
/// <param name="Email">Correo electrónico.</param>
/// <param name="IsDeleted">Borrado lógico: false = visible en los listados.</param>
/// <param name="CreatedAt">Alta de la cuenta (UTC).</param>
/// <param name="UpdatedAt">Última modificación (UTC).</param>
public sealed record ProyectarUsuario(
    long Id,
    string UserName,
    string? Email,
    bool IsDeleted,
    DateTime CreatedAt,
    DateTime UpdatedAt);
