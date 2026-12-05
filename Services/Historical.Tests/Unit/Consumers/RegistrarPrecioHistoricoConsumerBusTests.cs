using BuildingBlocks.Messaging.Contracts;
using CSharpFunctionalExtensions;
using MassTransit;
using MassTransit.Testing;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using TiendaApi.Api.Consumers;
using TiendaApi.Api.Errors;
using TiendaApi.Api.Services.Historial;

namespace TiendaApi.Tests.Unit.Consumers;

/// <summary>
///     P6 · Test del consumidor <see cref="RegistrarPrecioHistoricoConsumer" />
///     con el test harness de MassTransit (bus en memoria): publicar → consumir
///     → asertar.
///     🎓 Dinero = <c>decimal</c> de punta a punta: la aserción comprueba que el
///     valor llega SIN cambios de tipo al servicio de histórico (Cassandra).
/// </summary>
[TestFixture]
public class RegistrarPrecioHistoricoConsumerBusTests {
    private static Mock<IHistorialService> CrearHistorial() {
        Mock<IHistorialService> historial = new();
        historial.Setup(s => s.RegistrarPrecioAsync(7, 88.88m))
            .ReturnsAsync(UnitResult.Success<DomainError>());
        return historial;
    }

    private static ServiceProvider ConstruirProvider(IHistorialService historial) =>
        new ServiceCollection()
            .AddLogging()
            .AddSingleton(historial)
            .AddMassTransitTestHarness(x => x.AddConsumer<RegistrarPrecioHistoricoConsumer>())
            .BuildServiceProvider(true);

    [Test]
    public async Task Publicar_RegistrarPrecioHistorico_ConsumidorEscribeElPuntoDePrecio() {
        Mock<IHistorialService> historial = CrearHistorial();
        await using ServiceProvider provider = ConstruirProvider(historial.Object);

        ITestHarness harness = provider.GetRequiredService<ITestHarness>();
        await harness.Start();

        using (IServiceScope scope = provider.CreateScope()) {
            IPublishEndpoint endpoint = scope.ServiceProvider.GetRequiredService<IPublishEndpoint>();
            await endpoint.Publish(new RegistrarPrecioHistorico(7, 88.88m));
        }

        Assert.That(await harness.Consumed.Any<RegistrarPrecioHistorico>(), Is.True,
            "el consumidor debe recibir el evento publicado");
        historial.Verify(s => s.RegistrarPrecioAsync(7, 88.88m), Times.Once,
            "debe registrarse el punto de precio con producto y precio EXACTOS (decimal sin casts)");
    }

    [Test]
    public async Task Publicar_RegistrarPrecioDeProductoInvalido_NoEscribeEnElHistorico() {
        Mock<IHistorialService> historial = CrearHistorial();
        await using ServiceProvider provider = ConstruirProvider(historial.Object);

        ITestHarness harness = provider.GetRequiredService<ITestHarness>();
        await harness.Start();

        using (IServiceScope scope = provider.CreateScope()) {
            IPublishEndpoint endpoint = scope.ServiceProvider.GetRequiredService<IPublishEndpoint>();
            await endpoint.Publish(new RegistrarPrecioHistorico(0, 10m));
        }

        // 🎓 Consumo fallido registrado en el harness (ConsumeFault): no cuelga.
        Assert.That(await harness.Consumed.Any<RegistrarPrecioHistorico>(), Is.True,
            "el intento (aunque falle) debe quedar registrado en el harness");
        historial.Verify(s => s.RegistrarPrecioAsync(It.IsAny<long>(), It.IsAny<decimal>()), Times.Never,
            "un ProductoId inválido es un bug del productor: va al dead-letter, no a la serie");
    }
}
