using MassTransit;
using Microsoft.EntityFrameworkCore;

namespace TiendaApi.Api.Data;

/// <summary>
///     Base de datos del INBOX de <b>email</b> (D11 · deduplicación).
///     🎓 El bus garantiza <b>al menos una vez</b>: un mismo mensaje puede
///     llegar dos veces (requeue, crash entre la entrega y el ack…). En P8 se
///     midió que <c>email</c> lo procesaba DOS veces → el usuario recibiría
///     dos emails. La solución es el <b>inbox</b> de MassTransit
///     (<c>InboxState</c>): el consumidor registra el <c>MessageId</c> antes de
///     procesar y un duplicado se descarta ANTES de llegar al consumidor.
///     🎓 Es la ÚNICA base de datos de email y es minúscula: solo las tablas
///     del inbox/outbox de MassTransit (SQLite en un fichero — sin dependencia
///     de ningún contenedor). El correo sigue siendo mejor esfuerzo: esto no
///     cambia la entrega, solo evita el duplicado.
/// </summary>
public class EmailDbContext(DbContextOptions<EmailDbContext> options)
    : DbContext(options) {
    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder) {
        base.OnModelCreating(modelBuilder);

        // Las tres entidades del outbox/inbox de MassTransit (InboxState,
        // OutboxState, OutboxMessage): la clave alternativa (MessageId,
        // ConsumerId) de InboxState es la que hace la deduplicación.
        modelBuilder.AddTransactionalOutboxEntities();
    }
}
