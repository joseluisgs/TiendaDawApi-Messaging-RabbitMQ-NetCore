using System.Threading.Channels;
using BuildingBlocks.Messaging.Contracts;
using MassTransit;
using MassTransit.Testing;
using Microsoft.Extensions.DependencyInjection;
using TiendaApi.Api.Consumers;
using TiendaApi.Api.Services.Email;

namespace TiendaApi.Tests.Unit.Consumers;

/// <summary>
///     P8 · Medición del riesgo «email duplicados (at-least-once)»: el bus
///     garantiza <b>al menos una vez</b>, así que un mensaje puede repetirse
///     (pérdida de la confirmación, requeue del broker, reintento tras un
///     crash). Aquí se mide qué pasa cuando llega un duplicado con el MISMO
///     <c>MessageId</c> en un bus SIN inbox.
///     🎓 Resultado: el consumidor lo procesa **dos veces**. Desde D11 el
///     servicio SÍ tiene inbox (SQLite), pero este harness NO lo configura —
///     mide el comportamiento por defecto sin deduplicación. La contraparte
///     CON inbox está en
///     <see cref="Integration.Consumers.EmailInboxDuplicadosIntegrationTests" />
///     (se procesa una sola vez). Ver doc/39 §39.11.
/// </summary>
[TestFixture]
public class EnviarEmailDuplicadosTests {
    private static ServiceProvider ConstruirProvider() =>
        new ServiceCollection()
            .AddLogging()
            .AddSingleton(Channel.CreateUnbounded<EmailMessage>())
            .AddMassTransitTestHarness(x => x.AddConsumer<EnviarEmailConsumer>())
            .BuildServiceProvider(true);

    [Test]
    public async Task Publicar_el_mismoMensajeDosVeces_ElConsumidorLoProcesaDosVeces() {
        await using ServiceProvider provider = ConstruirProvider();

        ITestHarness harness = provider.GetRequiredService<ITestHarness>();
        await harness.Start();

        // El MISMO MessageId = exactamente lo que deduplicaría el inbox.
        Guid mismoId = NewId.NextGuid();
        EnviarEmail email = new("dupla@test.com", "Aviso duplicado", "<p>hola</p>", true);

        using (IServiceScope scope = provider.CreateScope()) {
            IPublishEndpoint endpoint = scope.ServiceProvider.GetRequiredService<IPublishEndpoint>();
            await endpoint.Publish(email, ctx => ctx.MessageId = mismoId);
            await endpoint.Publish(email, ctx => ctx.MessageId = mismoId);
        }

        Channel<EmailMessage> canal = provider.GetRequiredService<Channel<EmailMessage>>();

        // Espera (con tope) a que el consumidor termine con los dos envíos.
        int procesados = 0;
        DateTime limite = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < limite && procesados < 2) {
            if (canal.Reader.TryRead(out _)) {
                procesados++;
            } else {
                await Task.Delay(50);
            }
        }

        while (canal.Reader.TryRead(out _)) {
            procesados++;
        }

        Assert.That(procesados, Is.EqualTo(2),
            "Este harness NO tiene inbox → el duplicado se procesa DOS veces (el usuario " +
            "recibiría dos emails). Desde D11 el servicio real SÍ deduplica: ver " +
            "EmailInboxDuplicadosIntegrationTests (una sola vez)");
    }
}
