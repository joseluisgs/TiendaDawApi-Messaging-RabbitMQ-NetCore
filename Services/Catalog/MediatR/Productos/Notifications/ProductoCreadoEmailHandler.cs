using BuildingBlocks.Messaging.Contracts;
using MassTransit;
using MediatR;
using Serilog;
using TiendaApi.Api.Data;
using TiendaApi.Api.Dtos.Productos;
using TiendaApi.Api.Services.Email;

namespace TiendaApi.Api.MediatR.Productos.Notifications;

/// <summary>
///     Handler que envía un email al administrador cuando se crea un producto.
///     🎓 En el monolito encolaba el email en el propio proceso; aquí lo publica en
///     el BUS (RabbitMQ) y <b>email</b> lo consume de la cola. Si el broker no
///     responde, la creación del producto NO falla: mejor esfuerzo, como en el monolito.
/// </summary>
public class ProductoCreadoEmailHandler(
    IPublishEndpoint publishEndpoint,
    CatalogDbContext dbContext,
    IConfiguration configuration)
    : INotificationHandler<ProductoCreadoNotification> {
    /// <summary>
    ///     Procesa el evento ProductoCreado y envía el email de notificación al administrador.
    /// </summary>
    public async Task Handle(ProductoCreadoNotification notification, CancellationToken cancellationToken) {
        string? adminEmail = configuration["Smtp:AdminEmail"];
        if (string.IsNullOrEmpty(adminEmail)) {
            Log.Warning("Email de admin no configurado, saltando notificación");
            return;
        }

        ProductoDto producto = notification.Producto;
        string content = EmailTemplates.ProductoCreado(producto.Nombre, producto.Precio, producto.Stock, producto.Id);
        string body = EmailTemplates.CreateBase("Nuevo Producto Creado", content);

        try {
            await publishEndpoint.Publish(new EnviarEmail(
                adminEmail,
                "📧 Nuevo Producto en Tienda DAW",
                body,
                true));
            // P5: persiste la fila del outbox (el delivery service la enviara al broker).
            await dbContext.SaveChangesAsync();
            Log.Information("📧 [EMAIL] Notificación enviada: Producto creado ID={ProductoId}", producto.Id);
        } catch (Exception ex) {
            // Mejor esfuerzo: email-service no disponible → se registra y sigue.
            Log.Warning(ex, "el bus no disponible: no se pudo publicar el aviso del producto {ProductoId}",
                producto.Id);
        }
    }
}
