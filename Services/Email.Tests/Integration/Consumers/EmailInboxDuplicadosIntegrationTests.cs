using System.Threading.Channels;
using BuildingBlocks.Messaging.Contracts;
using MassTransit;
using MassTransit.EntityFrameworkCoreIntegration;
using MassTransit.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.RabbitMq;
using TiendaApi.Api.Consumers;
using TiendaApi.Api.Data;
using TiendaApi.Api.Services.Email;

namespace TiendaApi.Tests.Integration.Consumers;

/// <summary>
///     D11 · Integración con RabbitMQ REAL + el <b>inbox</b> de MassTransit
///     (SQLite): publicar DOS veces el mismo mensaje (mismo <c>MessageId</c>) y
///     comprobar que el consumidor lo procesa UNA sola vez.
///     🎓 Es la contraparte exacta de <see cref="EnviarEmailRabbitIntegrationTests" />
///     (ese bus NO tiene inbox → el duplicado se procesa dos veces): aquí se
///     configura <c>AddEntityFrameworkOutbox</c> + <c>UseEntityFrameworkOutbox</c>
///     IGUAL que el <c>Program</c> de email, de modo que el duplicado se
///     descarta ANTES de llegar al consumidor.
///     🎓 El contenedor es el MISMO patrón que el test hermano (misma tag que
///     los compose) y el fichero SQLite es temporal por ejecución.
/// </summary>
[TestFixture]
[Category("Integration")]
[NonParallelizable]
public class EmailInboxDuplicadosIntegrationTests {
    /// <summary>Tag unificada con docker-compose.local.yml / docker-compose.prod.yml.</summary>
    private const string Imagen = "rabbitmq:4-management-alpine";

    private RabbitMqContainer _contenedor = null!;
    private ServiceProvider _provider = null!;
    private ITestHarness _harness = null!;
    private string _inboxDb = null!;

    [OneTimeSetUp]
    public async Task OneTimeSetUp() {
        _contenedor = new RabbitMqBuilder(Imagen).Build();
        await _contenedor.StartAsync();

        Uri amqp = new(_contenedor.GetConnectionString());
        string[] credenciales = amqp.UserInfo.Split(':', 2);

        // Fichero SQLite temporal: sin restos entre ejecuciones de la suite.
        _inboxDb = Path.Combine(Path.GetTempPath(), $"email-inbox-{Guid.NewGuid()}.db");

        _provider = new ServiceCollection()
            .AddLogging()
            .AddSingleton(Channel.CreateUnbounded<EmailMessage>())
            .AddDbContext<EmailDbContext>(options => options.UseSqlite($"Data Source={_inboxDb}"))
            .AddMassTransitTestHarness(x => {
                // Mismo cableado que el Program de email: inbox en el endpoint
                // del consumidor (callback con IRegistrationContext) + outbox
                // de EF registrado en el bus.
                x.AddConsumer<EnviarEmailConsumer>().Endpoint(e =>
                    e.AddConfigureEndpointCallback((context, configurator) =>
                        configurator.UseEntityFrameworkOutbox<EmailDbContext>(context)));
                x.AddEntityFrameworkOutbox<EmailDbContext>(o => o.UseSqlite());
                x.UsingRabbitMq((context, cfg) => {
                    cfg.Host($"rabbitmq://{amqp.Host}:{amqp.Port}/", h => {
                        h.Username(credenciales[0]);
                        h.Password(credenciales.Length > 1 ? credenciales[1] : string.Empty);
                    });
                    cfg.ConfigureEndpoints(context);
                });
            })
            .BuildServiceProvider(true);

        // Crea las tablas del inbox (como hace el Program de email al arrancar).
        using IServiceScope scope = _provider.CreateScope();
        await scope.ServiceProvider.GetRequiredService<EmailDbContext>().Database.EnsureCreatedAsync();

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

        try {
            File.Delete(_inboxDb);
        } catch {
            // mejor esfuerzo: es un fichero temporal
        }
    }

    /// <summary>
    ///     D11 · El mismo <c>MessageId</c> publicado DOS veces contra el broker
    ///     real se procesa UNA sola vez: el inbox registra la clave
    ///     (MessageId, ConsumerId) y el duplicado se descarta antes del
    ///     consumidor — el usuario recibe UN email, no dos.
    /// </summary>
    [Test]
    public async Task Publicar_elMismoMensajeDosVeces_ConInbox_SeProcesaUnaSolaVez() {
        Channel<EmailMessage> canal = _provider.GetRequiredService<Channel<EmailMessage>>();

        // Drena lo que haya dejado otro test para medir solo esta prueba.
        while (canal.Reader.TryRead(out _)) {
            // vacío
        }

        Guid mismoId = NewId.NextGuid();
        EnviarEmail email = new("inbox-dup@test.com", "Duplicado con inbox", "<p>una vez</p>", true);

        using IServiceScope scope = _provider.CreateScope();
        IPublishEndpoint endpoint = scope.ServiceProvider.GetRequiredService<IPublishEndpoint>();
        await endpoint.Publish(email, ctx => ctx.MessageId = mismoId);
        await endpoint.Publish(email, ctx => ctx.MessageId = mismoId);

        // Espera (con tope) al PRIMER procesamiento…
        int procesados = 0;
        DateTime limite = DateTime.UtcNow.AddSeconds(15);
        while (DateTime.UtcNow < limite && procesados < 1) {
            if (canal.Reader.TryRead(out _)) {
                procesados++;
            } else {
                await Task.Delay(50);
            }
        }

        // …y margen para un hipotético segundo: sin inbox llegaría en
        // milisegundos (mismo test SIN inbox en EnviarEmailRabbitIntegrationTests).
        DateTime margen = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < margen) {
            if (canal.Reader.TryRead(out _)) {
                procesados++;
            } else {
                await Task.Delay(50);
            }
        }

        Assert.That(procesados, Is.EqualTo(1),
            "CON inbox (AddEntityFrameworkOutbox + UseEntityFrameworkOutbox) el duplicado por " +
            "MessageId se descarta antes del consumidor: el usuario recibe UN email");

        // La prueba de que deduplicó (y no de que el segundo se perdiera en el
        // camino): el inbox registra la clave del mensaje procesado.
        using IServiceScope lectura = _provider.CreateScope();
        EmailDbContext db = lectura.ServiceProvider.GetRequiredService<EmailDbContext>();
        InboxState? registro = await db.Set<InboxState>()
            .FirstOrDefaultAsync(i => i.MessageId == mismoId);

        Assert.That(registro, Is.Not.Null,
            "el inbox debe tener la fila (MessageId, ConsumerId) del mensaje procesado");
    }
}
