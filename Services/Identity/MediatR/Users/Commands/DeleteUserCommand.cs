using BuildingBlocks.Messaging.Contracts;
using CSharpFunctionalExtensions;
using MassTransit;
using MediatR;
using TiendaApi.Api.Errors;
using TiendaApi.Api.Errors.Usuarios;
using TiendaApi.Api.Models;
using TiendaApi.Api.Repositories.Usuarios;
using TiendaApi.Api.Services.Cache;

namespace TiendaApi.Api.MediatR.Users.Commands;

/// <summary>
///     Comando para eliminar un usuario.
/// </summary>
public record DeleteUserCommand(long Id)
    : IRequest<UnitResult<DomainError>>;

/// <summary>
///     Handler del comando DeleteUserCommand.
/// </summary>
public class DeleteUserCommandHandler(
    IUserRepository repository,
    ICacheService cacheService,
    IPublishEndpoint publishEndpoint)
    : IRequestHandler<DeleteUserCommand, UnitResult<DomainError>> {
    /// <inheritdoc />
    public async Task<UnitResult<DomainError>> Handle(
        DeleteUserCommand request, CancellationToken cancellationToken) {
        User? user = await repository.FindByIdAsync(request.Id);
        if (user is null or { IsDeleted: true }) {
            return UnitResult.Failure<DomainError>(UsuarioError.NotFound(request.Id));
        }

        user.IsDeleted = true;

        // Fase B: el borrado lógico publica IsDeleted=true para la copia de
        // statistics (upsert por Id; el consumidor nunca borra la fila).
        await publishEndpoint.Publish(new ProyectarUsuario(
            user.Id, user.UserName ?? string.Empty, user.Email, user.IsDeleted,
            user.CreatedAt, user.UpdatedAt), cancellationToken);

        // UpdateAsync → SaveChanges: usuario + outbox en la misma transacción.
        await repository.UpdateAsync(user);

        await cacheService.RemoveAsync($"usuarios:{request.Id}");


        return UnitResult.Success<DomainError>();
    }
}
