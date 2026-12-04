using MediatR;
using Microsoft.EntityFrameworkCore;
using TiendaApi.Api.Data;

namespace TiendaApi.Api.Infrastructures;

/// <summary>
///     P5 · Transacción ÚNICA de EF Core para los <c>Command</c> (mismo patrón
///     que Orders y Catalog): BeginTransaction → el handler guarda al usuario y
///     publica (el email de bienvenida entra por el outbox en la MISMA
///     transacción) → Commit = negocio + outbox ATÓMICOS.
///     🎓 Si algo falla no hay commit: todo-o-nada. Las queries (login, lecturas)
///     quedan fuera porque solo se envuelven peticiones "…Command".
/// </summary>
public class TransactionBehavior<TRequest, TResponse>(TiendaDbContext dbContext)
    : IPipelineBehavior<TRequest, TResponse> where TRequest : notnull {
    /// <inheritdoc />
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken) {
        if (!typeof(TRequest).Name.EndsWith("Command", StringComparison.Ordinal)) {
            return await next();
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        TResponse respuesta = await next();
        await transaction.CommitAsync(cancellationToken);
        return respuesta;
    }
}
