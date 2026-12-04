using BuildingBlocks.Messaging.Contracts;
using MassTransit;
using MediatR;
using TiendaApi.Api.Data;
using TiendaApi.Api.Services.Email;

namespace TiendaApi.Api.MediatR.Users.Notifications;

/// <summary>
///     Handler que envía el email de bienvenida cuando se publica UsuarioRegistradoNotification.
///     🎓 OPEN/CLOSED: el comando de registro no conoce el email. El envío real lo
///     hace el microservicio <c>email</c> (cola + SMTP + Polly) vía el BUS
///     (RabbitMQ): aquí solo se compone el mensaje y se publica; si el broker no
///     responde, el registro no falla (mejor esfuerzo, como el monolito con SMTP caído).
/// </summary>
public class UsuarioRegistradoBienvenidaEmailHandler(IPublishEndpoint publishEndpoint, TiendaDbContext dbContext)
    : INotificationHandler<UsuarioRegistradoNotification> {
    /// <inheritdoc />
    public async Task Handle(UsuarioRegistradoNotification notification, CancellationToken cancellationToken) {
        string content =
            $"<p>Hola <strong>{notification.Usuario.Username}</strong>, te damos la bienvenida a Tienda DAW.</p>";
        string body = EmailTemplates.CreateBase("Bienvenido a Tienda DAW", content);

        try {
            await publishEndpoint.Publish(new EnviarEmail(
                notification.Usuario.Email,
                "¡ Bienvenido a Tienda DAW",
                body,
                true));
            // P5: persiste la fila del outbox (el delivery service la enviara al broker).
            await dbContext.SaveChangesAsync();
        } catch (Exception) {
            // Mejor esfuerzo: como el monolito, un email que no se puede pedir
            // no debe romper el alta del usuario.
        }
    }
}
