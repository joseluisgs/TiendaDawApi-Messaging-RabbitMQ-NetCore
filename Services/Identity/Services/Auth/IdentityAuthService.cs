using BuildingBlocks.Messaging.Contracts;
using CSharpFunctionalExtensions;
using MassTransit;
using Microsoft.AspNetCore.Identity;
using TiendaApi.Api.Data;
using TiendaApi.Api.Dtos.Auth;
using TiendaApi.Api.Dtos.Usuarios;
using TiendaApi.Api.Errors;
using TiendaApi.Api.Models;
using AuthErrors = TiendaApi.Api.Errors.Auth.AuthError;

namespace TiendaApi.Api.Services.Auth;

/// <summary>
///     Servicio de autenticación con ASP.NET Core Identity.
///     🎓 Es el único modo de este repositorio: delega en UserManager/SignInManager
///     para:
///     - Hash de contraseñas (PBKDF2)
///     - Validación de credenciales y lockout
///     - Gestión de usuarios (CRUD con validaciones integradas)
///     El JWT lo genera <see cref="JwtService" /> con la sección compartida
///     <c>Jwt</c>; el middleware (BuildingBlocks) solo valida el token, no sabe
///     cómo se creó la sesión. Los comandos MediatR (CreateUserCommand, etc.)
///     trabajan sobre el mismo contrato <see cref="IAuthService" />.
/// </summary>
public class IdentityAuthService(
    UserManager<User> userManager,
    SignInManager<User> signInManager,
    IJwtService jwtService,
    IPublishEndpoint publishEndpoint,
    TiendaDbContext dbContext,
    ILogger<IdentityAuthService> logger
) : IAuthService {
    /// <summary>
    ///     Registra un nuevo usuario con Identity.
    /// </summary>
    public async Task<Result<AuthResponseDto, DomainError>> SignUpAsync(RegisterDto dto) {
        logger.LogInformation("SignUp (Identity) para: {Username}", dto.Username);

        var user = new User {
            UserName = dto.Username,
            Email = dto.Email,
            Role = UserRoles.USER
        };

        IdentityResult result = await userManager.CreateAsync(user, dto.Password);

        if (!result.Succeeded) {
            string errors = string.Join(", ", result.Errors.Select(e => e.Description));
            logger.LogWarning("SignUp falló: {Errors}", errors);

            if (result.Errors.Any(e => e.Code.Contains("Duplicate"))) {
                return Result.Failure<AuthResponseDto, DomainError>(AuthErrors.EmailExistente(dto.Email));
            }

            return Result.Failure<AuthResponseDto, DomainError>(
                new BusinessRuleError(errors));
        }

        // Fase B: el alta publica su estado para la copia de statistics.
        await PublicarProyeccionAsync(user);

        logger.LogInformation("Usuario Identity creado: {Email}", dto.Email);
        return Result.Success<AuthResponseDto, DomainError>(GenerateAuthResponse(user));
    }

    /// <summary>
    ///     Inicia sesión con Identity (verifica contraseña con PBKDF2).
    /// </summary>
    public async Task<Result<AuthResponseDto, DomainError>> SignInAsync(LoginDto dto) {
        logger.LogInformation("SignIn (Identity) para: {Username}", dto.Username);

        User? user = await userManager.FindByNameAsync(dto.Username)
                     ?? await userManager.FindByEmailAsync(dto.Username);

        if (user is null) {
            logger.LogWarning("SignIn falló: usuario no encontrado");
            return Result.Failure<AuthResponseDto, DomainError>(AuthErrors.CredencialesInvalidas());
        }

        SignInResult result = await signInManager.CheckPasswordSignInAsync(user, dto.Password, false);

        if (!result.Succeeded) {
            logger.LogWarning("SignIn falló: contraseña inválida");
            return Result.Failure<AuthResponseDto, DomainError>(AuthErrors.CredencialesInvalidas());
        }

        logger.LogInformation("SignIn exitoso: {Email}", user.Email);
        return Result.Success<AuthResponseDto, DomainError>(GenerateAuthResponse(user));
    }

    /// <summary>
    ///     Inicia sesión con proveedor externo (OAuth 2.0) usando Identity.
    /// </summary>
    public async Task<Result<AuthResponseDto, DomainError>> LoginExternalAsync(ExternalLoginDto info) {
        logger.LogInformation("Login externo (Identity) con {Provider}", info.LoginProvider);

        if (string.IsNullOrWhiteSpace(info.Email)) {
            return Result.Failure<AuthResponseDto, DomainError>(
                new BusinessRuleError("El proveedor no devolvió email"));
        }

        User? user = await userManager.FindByEmailAsync(info.Email);

        if (user is null) {
            user = new User {
                UserName = info.Email,
                Email = info.Email,
                Role = UserRoles.USER
            };
            await userManager.CreateAsync(user);
            // Fase B: el login externo también puede CREAR la cuenta — ese alta
            // publica su estado igual que el signup y el alta admin.
            await PublicarProyeccionAsync(user);
            logger.LogInformation("Usuario OAuth Identity creado: {Email}", info.Email);
        }

        // Vincular login externo (solo si aún no está vinculado)
        var loginInfo = new UserLoginInfo(info.LoginProvider, info.ProviderKey, info.LoginProvider);
        IList<UserLoginInfo> existingLogins = await userManager.GetLoginsAsync(user);
        if (!existingLogins.Any(l => l.LoginProvider == info.LoginProvider)) {
            await userManager.AddLoginAsync(user, loginInfo);
        }

        return Result.Success<AuthResponseDto, DomainError>(GenerateAuthResponse(user));
    }

    /// <summary>
    ///     Publica el estado del usuario para la proyección de statistics
    ///     (Fase B · slice pedidos y usuarios).
    ///     🎓 Sale por el OUTBOX de EF (P5): aquí solo se compone el mensaje y
    ///     se persiste la fila del outbox; el delivery service lo llevará al
    ///     broker. La alta ya la guardó UserManager, así que el SaveChanges de
    ///     aquí confirma usuario + outbox JUNTOS (misma transacción cuando el
    ///     comando va envuelto por <c>TransactionBehavior</c>).
    ///     ⚠️ A diferencia del email de bienvenida (mejor esfuerzo), aquí NO se
    ///     traga el error: si no se puede escribir el outbox, la copia de
    ///     statistics se quedaría sin ese usuario — el espejo es parte del
    ///     negocio transaccional, no un aviso.
    /// </summary>
    /// <param name="user">Usuario recién creado o modificado.</param>
    private async Task PublicarProyeccionAsync(User user) {
        await publishEndpoint.Publish(new ProyectarUsuario(
            user.Id,
            user.UserName ?? string.Empty,
            user.Email,
            user.IsDeleted,
            user.CreatedAt,
            user.UpdatedAt));
        await dbContext.SaveChangesAsync();
    }

    /// <summary>
    ///     Genera la respuesta con JWT (mismo flujo que modo Custom).
    /// </summary>
    private AuthResponseDto GenerateAuthResponse(User user) {
        string token = jwtService.GenerateToken(user);

        var userDto = new UserDto(
            user.Id,
            user.UserName ?? string.Empty,
            user.Email ?? string.Empty,
            user.Avatar ?? string.Empty,
            user.Role,
            user.CreatedAt
        );

        return new AuthResponseDto(token, userDto);
    }
}
