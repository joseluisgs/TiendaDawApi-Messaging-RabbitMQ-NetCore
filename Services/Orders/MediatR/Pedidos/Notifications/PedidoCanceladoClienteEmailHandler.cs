using BuildingBlocks.Messaging.Contracts;
using MassTransit;
using MediatR;
using Serilog;
using TiendaApi.Api.Dtos.Pedidos;
using TiendaApi.Api.Services.Email;

namespace TiendaApi.Api.MediatR.Pedidos.Notifications;

/// <summary>
///     Handler que envía al CLIENTE el aviso de cancelación de su pedido.
///     📧 Matriz de emails: el usuario recibe todo lo que pasa a su pedido; el
///     admin recibe además su aviso de gestión (PedidoCanceladoEmailHandler).
/// </summary>
public class PedidoCanceladoClienteEmailHandler(IPublishEndpoint publishEndpoint)
    : INotificationHandler<PedidoCanceladoNotification> {
    /// <inheritdoc />
    public async Task Handle(PedidoCanceladoNotification notification, CancellationToken cancellationToken) {
        DestinatarioDto? destinatario = notification.Destinatario;
        if (string.IsNullOrWhiteSpace(destinatario?.Email)) {
            return;
        }

        string content = EmailTemplates.PedidoCanceladoCliente(
            notification.PedidoId,
            notification.Total,
            destinatario.NombreCompleto);

        try {
            await publishEndpoint.Publish(new EnviarEmail(destinatario.Email,
                $"🚫 Tu pedido #{notification.PedidoId} ha sido cancelado",
                EmailTemplates.CreateBase($"Pedido #{notification.PedidoId} cancelado", content), true));
            Log.Information("📧 [EMAIL] Cancelación encolada para el cliente: {PedidoId} -> {Email}",
                notification.PedidoId, destinatario.Email);
        } catch (Exception ex) {
            // 📧 Mejor esfuerzo: email caído NO rompe la operación del pedido.
            Log.Warning(ex, "PedidoCanceladoClienteEmailHandler: el bus no disponible, no se encoló el aviso");
        }
    }
}
