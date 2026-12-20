using Refit;

namespace TiendaApi.Api.Services.Identity;

/// <summary>
///     Contrato Refit del microservicio <b>identity</b> (R7) para statistics.
///     🎓 <b>Fase B · slice pedidos y usuarios</b>: las vistas ya NO leen los
///     usuarios por Refit en cada cálculo — se leen de la proyección local
///     <c>statistics_db</c>, alimentada por los eventos <c>ProyectarUsuario</c>
///     que identity publica desde B4. Lo único que queda es la
///     <b>instantánea</b> de arranque por la ruta interna (sin JWT).
/// </summary>
public interface IUsersApi {
    /// <summary>
    ///     Instantánea de usuarios visibles para el backfill (ruta interna,
    ///     R7): la pública exige ADMIN y en el arranque no hay token.
    /// </summary>
    [Get("/internal/users/activos")]
    Task<List<UsuarioSnapshot>> GetUsuariosSnapshotAsync();
}

/// <summary>Campos de usuario que usa el cálculo de estadísticas.</summary>
public sealed record UsuarioSnapshot(long Id, string UserName, DateTime CreatedAt);
