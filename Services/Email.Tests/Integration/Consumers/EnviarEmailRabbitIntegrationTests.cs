using System.Threading.Channels;
using BuildingBlocks.Messaging.Contracts;
using MassTransit;
using MassTransit.Testing;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.RabbitMq;
using TiendaApi.Api.Consumers;
using TiendaApi.Api.Services.Email;

namespace TiendaApi.Tests.Integration.Consumers;

/// <summary>
///     P6 · Integración con RabbitMQ REAL en contenedor: publicar → consumir →
///     asertar a través del broker de verdad (no del bus en memoria).
///     🎓 Diferencia con los tests unitarios del harness: aquí el mensaje sale
///     por la red a una cola real y vuelve al consumidor, de modo que comprueba
///     también la configuración de transporte (host, credenciales, formato de
///     colas). El contenedor se fija en la MISMA tag que los compose
///     (rabbitmq:4-management-alpine) y su wait strategy ya espera el mensaje
///     "Server startup complete" antes de devolver.
/// </summary>
[TestFixture]
[Category("Integration")]
[NonParallelizable]
public class EnviarEmailRabbitIntegrationTests {
    /// <summary>Tag unificada con docker-compose.local.yml / docker-compose.prod.yml.</summary>
    private const string Imagen = "rabbitmq:4-management-alpine";

    private RabbitMqContainer _contenedor = null!;
    private ServiceProvider _provider = null!;
    private ITestHarness _harness = null!;

    [OneTimeSetUp]
    public async Task OneTimeSetUp() {
        _contenedor = new RabbitMqBuilder(Imagen).Build();
        await _contenedor.StartAsync();

        Uri amqp = new(_contenedor.GetConnectionString());
        string[] credenciales = amqp.UserInfo.Split(':', 2);

        _provider = new ServiceCollection()
            .AddLogging()
            .AddSingleton(Channel.CreateUnbounded<EmailMessage>())
            .AddMassTransitTestHarness(x => {
                x.AddConsumer<EnviarEmailConsumer>();
                x.UsingRabbitMq((context, cfg) => {
                    cfg.Host($"rabbitmq://{amqp.Host}:{amqp.Port}/", h => {
                        h.Username(credenciales[0]);
                        h.Password(credenciales.Length > 1 ? credenciales[1] : string.Empty);
                    });
                    cfg.ConfigureEndpoints(context);
                });
            })
            .BuildServiceProvider(true);

        _harness = _provider.GetRequiredService<ITestHarness>();
        await _harness.Start();
    }

    [OneTimeTearDown]
    public async Task OneTimeTearDown() {
        if (_provider is not null) {
            await _provider.DisposeAsync();
        }

        if (_contenedor is not null) {
            await _contenedor.DisposeAsync();
        }
    }

    [Test]
    public async Task Publicar_ConElBrokerDeRabbit_ConsumidorRecibeYEncolaElEmail() {
        using IServiceScope scope = _provider.CreateScope();
        IPublishEndpoint endpoint = scope.ServiceProvider.GetRequiredService<IPublishEndpoint>();

        await endpoint.Publish(new EnviarEmail("broker@test.com", "Desde RabbitMQ", "<p>cola real</p>", true));

        Assert.That(await _harness.Consumed.Any<EnviarEmail>(), Is.True,
            "el mensaje debe recorrer la cola real de RabbitMQ hasta el consumidor");

        Channel<EmailMessage> canal = _provider.GetRequiredService<Channel<EmailMessage>>();
        Assert.That(canal.Reader.TryRead(out EmailMessage? mensaje), Is.True,
            "el consumidor debe haber encolado el email procesado desde el broker");
        Assert.That(mensaje!.To, Is.EqualTo("broker@test.com"));
        Assert.That(mensaje.Subject, Is.EqualTo("Desde RabbitMQ"));
    }

    /// <summary>
    ///     P8 · Medición in vivo del riesgo «duplicados»: el broker entrega
    ///     <b>al menos una vez</b> y MassTransit deduplicaría por
    ///     <c>MessageId</c>… pero solo si el consumidor tiene <b>inbox</b>
    ///     configurado en SU bus. Este test usa un bus SIN inbox (como el
    ///     comportamiento por defecto) y comprueba que los DOS llegan a la
    ///     cola del <see cref="EmailBackgroundService" />. La contraparte CON
    ///     inbox (D11: el servicio real deduplica) está en
    ///     <see cref="EmailInboxDuplicadosIntegrationTests" />.
    /// </summary>
    [Test]
    public async Task Publicar_elMismoMensajeDosVeces_ContraElBrokerReal_SeProcesaDosVeces() {
        Channel<EmailMessage> canal = _provider.GetRequiredService<Channel<EmailMessage>>();

        // Drena lo que haya dejado el test anterior para medir solo lo de esta prueba.
        while (canal.Reader.TryRead(out _)) {
            // vacío
        }

        Guid mismoId = NewId.NextGuid();
        EnviarEmail email = new("duplicado@test.com", "Duplicado por broker", "<p>dos veces</p>", true);

        using IServiceScope scope = _provider.CreateScope();
        IPublishEndpoint endpoint = scope.ServiceProvider.GetRequiredService<IPublishEndpoint>();
        await endpoint.Publish(email, ctx => ctx.MessageId = mismoId);
        await endpoint.Publish(email, ctx => ctx.MessageId = mismoId);

        int procesados = 0;
        DateTime limite = DateTime.UtcNow.AddSeconds(15);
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
            "Con este bus SIN inbox el mismo MessageId se procesa dos veces: el usuario " +
            "recibiría dos emails (D11 lo resuelve en el servicio real — ver " +
            "EmailInboxDuplicadosIntegrationTests)");
    }
}
