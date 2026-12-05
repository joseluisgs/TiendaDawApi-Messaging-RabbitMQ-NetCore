using System.Threading.Channels;
using BuildingBlocks.Messaging.Contracts;
using MassTransit;
using MassTransit.Testing;
using Microsoft.Extensions.DependencyInjection;
using TiendaApi.Api.Consumers;
using TiendaApi.Api.Services.Email;

namespace TiendaApi.Tests.Unit.Consumers;

/// <summary>
///     P6 · Test del consumidor <see cref="EnviarEmailConsumer" /> con el test
///     harness de MassTransit (bus en memoria): publicar → consumir → asertar,
///     sin broker ni contenedor.
///     🎓 El harness monta un bus in-memory con el consumidor registrado y el
///     MISMO transporte que en producción; lo que se comprueba después es el
///     efecto real (el email acabado en el <c>Channel</c> que consume el
///     <c>EmailBackgroundService</c>).
/// </summary>
[TestFixture]
public class EnviarEmailConsumerBusTests {
    private static ServiceProvider ConstruirProvider() =>
        new ServiceCollection()
            .AddLogging()
            .AddSingleton(Channel.CreateUnbounded<EmailMessage>())
            .AddMassTransitTestHarness(x => x.AddConsumer<EnviarEmailConsumer>())
            .BuildServiceProvider(true);

    [Test]
    public async Task Publicar_EnviarEmailValido_ConsumidorLoEncolaEnElCanal() {
        await using ServiceProvider provider = ConstruirProvider();

        ITestHarness harness = provider.GetRequiredService<ITestHarness>();
        await harness.Start();

        using (IServiceScope scope = provider.CreateScope()) {
            IPublishEndpoint endpoint = scope.ServiceProvider.GetRequiredService<IPublishEndpoint>();
            await endpoint.Publish(new EnviarEmail("alumno@test.com", "Asunto de prueba", "<p>hola</p>", true));
        }

        Assert.That(await harness.Consumed.Any<EnviarEmail>(), Is.True,
            "el consumidor debe recibir el mensaje publicado");

        Channel<EmailMessage> canal = provider.GetRequiredService<Channel<EmailMessage>>();
        Assert.That(canal.Reader.TryRead(out EmailMessage? mensaje), Is.True,
            "el consumidor debe haber encolado el email para el BackgroundService");
        Assert.That(mensaje!.To, Is.EqualTo("alumno@test.com"));
        Assert.That(mensaje.Subject, Is.EqualTo("Asunto de prueba"));
        Assert.That(mensaje.IsHtml, Is.True);
    }

    [Test]
    public async Task Publicar_EnviarEmailSinDestinatario_NoSeEncolaNada() {
        await using ServiceProvider provider = ConstruirProvider();

        ITestHarness harness = provider.GetRequiredService<ITestHarness>();
        await harness.Start();

        using (IServiceScope scope = provider.CreateScope()) {
            IPublishEndpoint endpoint = scope.ServiceProvider.GetRequiredService<IPublishEndpoint>();
            await endpoint.Publish(new EnviarEmail("", "Asunto de prueba", "<p>hola</p>", true));
        }

        // 🎓 El intento FALLIDO también se registra en el harness (ConsumeFault),
        // así que Any<T>() no cuelga cuando el consumidor lanza la excepción de
        // validación → reintentos → cola _error (dead-letter).
        Assert.That(await harness.Consumed.Any<EnviarEmail>(), Is.True,
            "el intento (aunque falle) debe quedar registrado en el harness");

        Channel<EmailMessage> canal = provider.GetRequiredService<Channel<EmailMessage>>();
        Assert.That(canal.Reader.TryRead(out _), Is.False,
            "un mensaje incompleto no debe encolarse: es un bug del productor");
    }
}
