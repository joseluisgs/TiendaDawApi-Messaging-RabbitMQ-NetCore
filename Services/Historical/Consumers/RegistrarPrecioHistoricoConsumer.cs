using BuildingBlocks.Messaging.Contracts;
using MassTransit;
using TiendaApi.Api.Services.Historial;

namespace TiendaApi.Api.Consumers;

/// <summary>
///     Consumidor del evento <c>RegistrarPrecioHistorico</c> (bus RabbitMQ, P4):
///     escribe el punto de precio en las series de Cassandra a través de
///     <see cref="IHistorialService" /> — la MISMA ruta que el endpoint interno
///     HTTP, pero sin HTTP: catalog publica y sigue; si historical está caído, el
///     mensaje espera en la cola del broker en lugar de perderse.
///     🎓 Validación defensiva: un mensaje con datos corruptos es un BUG del
///     productor → se lanza excepción → reintentos → cola _error (dead-letter),
///     visible en lugar de escribir basura en la serie.
/// </summary>
public sealed class RegistrarPrecioHistoricoConsumer(
    IHistorialService historialService,
    ILogger<RegistrarPrecioHistoricoConsumer> logger) : IConsumer<RegistrarPrecioHistorico> {
    /// <inheritdoc />
    public async Task Consume(ConsumeContext<RegistrarPrecioHistorico> context) {
        RegistrarPrecioHistorico mensaje = context.Message;

        if (mensaje.ProductoId <= 0) {
            throw new InvalidOperationException(
                $"RegistrarPrecioHistorico inválido: ProductoId={mensaje.ProductoId}");
        }

        // Dinero = decimal de punta a punta: sin casts en ningún punto de la cadena.
        await historialService.RegistrarPrecioAsync(mensaje.ProductoId, mensaje.Precio);
        logger.LogInformation("📈 [HISTORIAL] Precio registrado desde el bus: producto {ProductoId} -> {Precio}",
            mensaje.ProductoId, mensaje.Precio);
    }
}
