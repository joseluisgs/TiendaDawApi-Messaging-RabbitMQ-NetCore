using BuildingBlocks.Messaging.Contracts;
using CSharpFunctionalExtensions;
using FluentValidation;
using FluentValidation.Results;
using MassTransit;
using MediatR;
using Microsoft.AspNetCore.Identity;
using TiendaApi.Api.Dtos.Usuarios;
using TiendaApi.Api.Errors;
using TiendaApi.Api.Errors.Usuarios;
using TiendaApi.Api.Mappers;
using TiendaApi.Api.Models;
using TiendaApi.Api.Repositories.Usuarios;
using TiendaApi.Api.Services.Cache;
using ValidationResult = FluentValidation.Results.ValidationResult;

namespace TiendaApi.Api.MediatR.Users.Commands;

/// <summary>
///     Comando para actualizar un usuario.
/// </summary>
public record UpdateUserCommand(long Id, UserUpdateDto Dto)
    : IRequest<Result<UserDto, DomainError>>;

/// <summary>
///     Handler del comando UpdateUserCommand. Si viene contraseña nueva, la gestiona
///     <c>UserManager</c> (solo Identity: hash PBKDF2 — no BCrypt).
/// </summary>
public class UpdateUserCommandHandler(
    UserManager<User> userManager,
    IUserRepository repository,
    IValidator<UserUpdateDto> validator,
    ICacheService cacheService,
    IPublishEndpoint publishEndpoint)
    : IRequestHandler<UpdateUserCommand, Result<UserDto, DomainError>> {
    /// <inheritdoc />
    public async Task<Result<UserDto, DomainError>> Handle(
        UpdateUserCommand request, CancellationToken cancellationToken) {
        User? user = await repository.FindByIdAsync(request.Id);
        if (user is null or { IsDeleted: true }) {
            return Result.Failure<UserDto, DomainError>(UsuarioError.NotFound(request.Id));
        }

        ValidationResult validationResult = await validator.ValidateAsync(request.Dto, cancellationToken);
        if (!validationResult.IsValid) {
            var errors = validationResult.Errors
                .GroupBy(e => e.PropertyName)
                .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray());
            return Result.Failure<UserDto, DomainError>(UsuarioError.ValidacionConCampos(errors));
        }

        if (!string.IsNullOrWhiteSpace(request.Dto.Email) && request.Dto.Email != user.Email) {
            User? existing = await repository.FindByEmailAsync(request.Dto.Email);
            if (existing is not null && existing.Id != request.Id) {
                return Result.Failure<UserDto, DomainError>(UsuarioError.EmailExistente(request.Dto.Email));
            }

            user.Email = request.Dto.Email;
        }

        if (!string.IsNullOrWhiteSpace(request.Dto.Password)) {
            // Solo Identity: el cambio de contraseña pasa por UserManager (PBKDF2).
            IdentityResult reset = await userManager.RemovePasswordAsync(user);
            if (!reset.Succeeded) {
                var errors = new Dictionary<string, string[]> {
                    ["password"] = reset.Errors.Select(e => e.Description).ToArray()
                };
                return Result.Failure<UserDto, DomainError>(UsuarioError.ValidacionConCampos(errors));
            }

            IdentityResult add = await userManager.AddPasswordAsync(user, request.Dto.Password);
            if (!add.Succeeded) {
                var errors = new Dictionary<string, string[]> {
                    ["password"] = add.Errors.Select(e => e.Description).ToArray()
                };
                return Result.Failure<UserDto, DomainError>(UsuarioError.ValidacionConCampos(errors));
            }
        }

        // Fase B: la actualización publica el estado nuevo para la copia de
        // statistics. Se publica ANTES del guardado: con el outbox de EF (P5),
        // UpdateAsync → SaveChanges persiste usuario + fila del outbox en la
        // MISMA transacción (patrón corregido en B1: publicar antes del último
        // SaveChanges, o la fila nunca se guarda).
        await publishEndpoint.Publish(new ProyectarUsuario(
            user.Id, user.UserName ?? string.Empty, user.Email, user.IsDeleted,
            user.CreatedAt, user.UpdatedAt), cancellationToken);

        User updated = await repository.UpdateAsync(user);
        UserDto dto = updated.ToDto();

        await cacheService.RemoveAsync($"usuarios:{request.Id}");


        return Result.Success<UserDto, DomainError>(dto);
    }
}
