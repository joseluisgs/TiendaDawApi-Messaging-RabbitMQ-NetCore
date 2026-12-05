using System.Threading.Channels;
using BuildingBlocks.Messaging.Contracts;
using MassTransit;
using TiendaApi.Api.Services.Email;

namespace TiendaApi.Api.Consumers;

/// <summary>
///     Consumidor del comando <c>EnviarEmail</c> (bus RabbitMQ, P2): valida y
///     ENCOLA en el <see cref="Channel{TMessage}" /> que ya consume el
///     <see cref="EmailBackgroundService" /> — exactamente lo que hacía
///     <c>InternalEmailsController</c> (borrado en P7) por HTTP, pero desacoplado: el productor
///     (identity, catalog, orders) publica sin necesitar que email-service esté
///     vivo en ese instante; si está caído, el mensaje espera en la cola del broker.
///     🎓 Si el mensaje viene incompleto se lanza excepción → la política de
///     reintentos del bus (3 con backoff) lo agota → cola <c>_error</c>
///     (dead-letter): un mensaje inválido es un BUG del productor y se hace
///     visible, no se pierde en silencio.
/// </summary>
public sealed class EnviarEmailConsumer(
    Channel<EmailMessage> emailChannel,
    ILogger<EnviarEmailConsumer> logger) : IConsumer<EnviarEmail> {
    /// <inheritdoc />
    public async Task Consume(ConsumeContext<EnviarEmail> context) {
        EnviarEmail mensaje = context.Message;

        if (string.IsNullOrWhiteSpace(mensaje.To) ||
            string.IsNullOrWhiteSpace(mensaje.Subject) ||
            string.IsNullOrWhiteSpace(mensaje.Body)) {
            throw new InvalidOperationException(
                $"EnviarEmail incompleto (To/Subject/Body obligatorios): To='{mensaje.To}'");
        }

        // Escritura no bloqueante en el canal: el BackgroundService se encarga
        // del envío SMTP (misma cola interna que antes, sin cambiar el flujo).
        await emailChannel.Writer.WriteAsync(new EmailMessage {
            To = mensaje.To,
            Subject = mensaje.Subject,
            Body = mensaje.Body,
            IsHtml = mensaje.IsHtml
        }, context.CancellationToken);

        logger.LogInformation("📧 [EMAIL] Encolado desde el bus: {Subject} -> {To}",
            mensaje.Subject, mensaje.To);
    }
}
