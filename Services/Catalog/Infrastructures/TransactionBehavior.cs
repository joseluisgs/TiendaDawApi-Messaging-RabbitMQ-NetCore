using MediatR;
using Microsoft.EntityFrameworkCore;
using TiendaApi.Api.Data;

namespace TiendaApi.Api.Infrastructures;

/// <summary>
///     P5 · Transacción ÚNICA de EF Core para los <c>Command</c> (patrón del
///     Sample-Outbox oficial de MassTransit): BeginTransaction → el handler
///     escribe (los SaveChanges de los repos y de los notification handlers
///     quedan DENTRO sin commitear) y publica (las filas del outbox entran en la
///     MISMA transacción) → Commit = negocio + outbox ATÓMICOS (todo-o-nada).
///     🎓 Si cualquier handler lanza (p.ej. Mongo caído), no hay commit: la
///     transacción se revierte al hacer dispose y NO queda nada a medias — la
///     semántica del 500 pasa a ser "nada ocurrió" (antes: 500 con el producto
///     ya creado). Las queries quedan fuera (solo peticiones "…Command").
///     Efecto secundario documentado: las invalidaciones de caché de los
///     handlers ocurren antes del commit (ventana de milisegundos).
/// </summary>
public class TransactionBehavior<TRequest, TResponse>(CatalogDbContext dbContext)
    : IPipelineBehavior<TRequest, TResponse> where TRequest : notnull {
    /// <inheritdoc />
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken) {
        if (!typeof(TRequest).Name.EndsWith("Command", StringComparison.Ordinal)) {
            return await next();
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        TResponse respuesta = await next();

        // P6-B1: persiste lo que cualquier punto de publicación haya dejado en el
        // change tracker. El outbox SOLO se escribe con `SaveChanges`, de modo
        // que una publicación hecha después del último SaveChanges del handler
        // se perdería en silencio (la fila nunca llega a OutboxMessage). Se guarda
        // DENTRO de la transacción: el commit sigue siendo todo-o-nada.
        await dbContext.SaveChangesAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return respuesta;
    }
}
