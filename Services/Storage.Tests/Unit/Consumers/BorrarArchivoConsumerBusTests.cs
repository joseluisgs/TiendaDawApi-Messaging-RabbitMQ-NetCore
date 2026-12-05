using BuildingBlocks.Messaging.Contracts;
using CSharpFunctionalExtensions;
using MassTransit;
using MassTransit.Testing;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using TiendaApi.Api.Consumers;
using TiendaApi.Api.Errors;
using TiendaApi.Api.Services.Storage;

namespace TiendaApi.Tests.Unit.Consumers;

/// <summary>
///     P6 · Test del consumidor <see cref="BorrarArchivoConsumer" /> con el test
///     harness de MassTransit (bus en memoria): publicar → consumir → asertar.
///     🎓 Se mockea <see cref="IStorageService" /> porque el borrado real de
///     ficheros ya está cubierto por su propio test: aquí lo que importa es que
///     el MENSAJE del bus llega al consumidor y se delega con la URL correcta.
/// </summary>
[TestFixture]
public class BorrarArchivoConsumerBusTests {
    private const string Url = "/storage/uploads/productos/uuid-prueba.jpg";

    private static Mock<IStorageService> CrearStorage() {
        Mock<IStorageService> storage = new();
        storage.Setup(s => s.DeleteFileAsync(Url))
            .ReturnsAsync(Result.Success<bool, DomainError>(true));
        return storage;
    }

    private static ServiceProvider ConstruirProvider(IStorageService storage) =>
        new ServiceCollection()
            .AddLogging()
            .AddSingleton(storage)
            .AddMassTransitTestHarness(x => x.AddConsumer<BorrarArchivoConsumer>())
            .BuildServiceProvider(true);

    [Test]
    public async Task Publicar_BorrarArchivoValido_ConsumidorBorraElFichero() {
        Mock<IStorageService> storage = CrearStorage();
        await using ServiceProvider provider = ConstruirProvider(storage.Object);

        ITestHarness harness = provider.GetRequiredService<ITestHarness>();
        await harness.Start();

        using (IServiceScope scope = provider.CreateScope()) {
            IPublishEndpoint endpoint = scope.ServiceProvider.GetRequiredService<IPublishEndpoint>();
            await endpoint.Publish(new BorrarArchivo(Url));
        }

        Assert.That(await harness.Consumed.Any<BorrarArchivo>(), Is.True,
            "el consumidor debe recibir el mensaje publicado");
        storage.Verify(s => s.DeleteFileAsync(Url), Times.Once,
            "debe llamarse al storage UNA vez con la URL del mensaje");
    }

    [Test]
    public async Task Publicar_BorrarArchivoSinUrl_NoTocaElStorage() {
        Mock<IStorageService> storage = CrearStorage();
        await using ServiceProvider provider = ConstruirProvider(storage.Object);

        ITestHarness harness = provider.GetRequiredService<ITestHarness>();
        await harness.Start();

        using (IServiceScope scope = provider.CreateScope()) {
            IPublishEndpoint endpoint = scope.ServiceProvider.GetRequiredService<IPublishEndpoint>();
            await endpoint.Publish(new BorrarArchivo(""));
        }

        // 🎓 Consumo fallido registrado en el harness (ConsumeFault): no cuelga.
        Assert.That(await harness.Consumed.Any<BorrarArchivo>(), Is.True,
            "el intento (aunque falle) debe quedar registrado en el harness");
        storage.Verify(s => s.DeleteFileAsync(It.IsAny<string>()), Times.Never,
            "sin Url no hay fichero que borrar: el mensaje va al dead-letter, no al storage");
    }
}
