using BuildingBlocks.Messaging.Contracts;
using MassTransit;
using MediatR;
using Serilog;
using TiendaApi.Api.Data;

namespace TiendaApi.Api.MediatR.Productos.Notifications;

/// <summary>
///     Handler que escribe los puntos de precio en las series (histórico de precios
///     Q-A + informe del día Q-C). Escucha DOS eventos:
///     📌 ProductoCreadoNotification → punto de NACIMIENTO: el precio inicial
///     también es un punto de la serie (sin él, un producto que nunca se
///     actualiza tendría el historial vacío para siempre).
///     📌 ProductoActualizadoNotification → solo si el precio DE VERDAD cambió
///     (compara con PrecioAnterior): el historial registra cambios, no
///     eventos de edición - un update de solo stock o de imagen no genera
///     punto, y el informe Q-C solo cuenta cambios reales.
///     ✅ Se AWAIT la publicación en el BUS: el consumidor de historical escribe
///     el punto en milisegundos (el E2E lo lee con su delay de 250ms, de sobra).
///     🎓 En el monolito esto hablaba directo con Cassandra (<c>IHistorialRepository</c>);
///     aquí se PUBLICA <c>RegistrarPrecioHistorico</c> en RabbitMQ y el consumidor
///     de <b>historical</b> (dueño de las series) lo escribe, con la MISMA
///     semántica degradada: si el broker cae, nada se rompe.
/// </summary>
public class PrecioHistoricoHandler(IPublishEndpoint publishEndpoint, CatalogDbContext dbContext)
    : INotificationHandler<ProductoCreadoNotification>
        , INotificationHandler<ProductoActualizadoNotification> {
    /// <summary>
    ///     Registra el precio resultante de la actualización, SOLO si cambió.
    /// </summary>
    public async Task Handle(ProductoActualizadoNotification notification, CancellationToken cancellationToken) {
        if (notification.PrecioAnterior == notification.Producto.Precio) {
            return; // no es un cambio de precio: nada que registrar
        }

        await PublicarPrecioAsync(notification.Producto.Id, notification.Producto.Precio);
    }

    /// <summary>
    ///     Registra el precio de nacimiento del producto en las tablas de serie.
    /// </summary>
    public async Task Handle(ProductoCreadoNotification notification, CancellationToken cancellationToken) {
        await PublicarPrecioAsync(notification.Producto.Id, notification.Producto.Precio);
    }

    /// <summary>
    ///     Escritura compartida por ambos eventos: crea el punto de precio en las
    ///     dos tablas de serie (Q-A histórico + Q-C informe del día).
    /// </summary>
    private async Task PublicarPrecioAsync(long productoId, decimal precio) {
        try {
            await publishEndpoint.Publish(new RegistrarPrecioHistorico(productoId, precio));
            // P5: persiste la fila del outbox (el delivery service la enviara al broker).
            await dbContext.SaveChangesAsync();
        } catch (Exception ex) {
            Log.Warning(ex, "el bus no disponible: no se publicó el precio del producto {ProductoId} (modo degradado)",
                productoId);
        }
    }
}
