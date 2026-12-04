using MassTransit.MongoDbIntegration;
using MediatR;

namespace TiendaApi.Api.Infrastructures;

/// <summary>
///     Behavior MediatR que envuelve los <c>Command</c> de pedidos en UNA
///     transacción de MongoDB (P5): el repositorio escribe con la sesión del
///     outbox y las publicaciones de los notification handlers se enlistan en la
///     misma transacción → un único commit para negocio + outbox (patrón del
///     Sample-Outbox oficial de MassTransit v8).
///     🎓 Las queries NO abren transacción (solo se envuelven peticiones que
///     terminan en "Command"). Si el handler lanza, no hay commit: el driver
///     aborta la transacción al disposed y no persiste nada (todo-o-nada).
/// </summary>
public class TransactionBehavior<TRequest, TResponse>(MongoDbContext dbContext)
    : IPipelineBehavior<TRequest, TResponse> where TRequest : notnull {
    /// <inheritdoc />
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken) {
        if (!typeof(TRequest).Name.EndsWith("Command", StringComparison.Ordinal)) {
            return await next();
        }

        await dbContext.BeginTransaction(cancellationToken);
        TResponse respuesta = await next();
        await dbContext.CommitTransaction(cancellationToken);
        return respuesta;
    }
}
