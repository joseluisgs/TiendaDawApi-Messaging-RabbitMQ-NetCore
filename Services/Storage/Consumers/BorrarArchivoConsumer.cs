using BuildingBlocks.Messaging.Contracts;
using MassTransit;
using TiendaApi.Api.Services.Storage;

namespace TiendaApi.Api.Consumers;

/// <summary>
///     Consumidor del comando <c>BorrarArchivo</c> (bus RabbitMQ, P3): borra el
///     fichero a través de <see cref="IStorageService" /> — el MISMO camino que el
///     endpoint interno HTTP de storage, pero sin HTTP: el productor (catalog)
///     no necesita que storage esté vivo en ese instante (el mensaje espera en
///     la cola del broker).
///     🎓 El borrado es IDEMPOTENTE (si el fichero no existe no falla), así que
///     es seguro con la semántica at-least-once del bus: un duplicado no rompe
///     nada. Si el mensaje llega inválido se lanza excepción → reintentos →
///     cola _error (dead-letter), visible como bug del productor.
/// </summary>
public sealed class BorrarArchivoConsumer(
    IStorageService storageService,
    ILogger<BorrarArchivoConsumer> logger) : IConsumer<BorrarArchivo> {
    /// <inheritdoc />
    public async Task Consume(ConsumeContext<BorrarArchivo> context) {
        BorrarArchivo mensaje = context.Message;

        if (string.IsNullOrWhiteSpace(mensaje.Url)) {
            throw new InvalidOperationException("BorrarArchivo sin Url: no hay fichero que borrar");
        }

        await storageService.DeleteFileAsync(mensaje.Url);
        logger.LogInformation("🗑️ [STORAGE] Borrado desde el bus: {Url}", mensaje.Url);
    }
}
