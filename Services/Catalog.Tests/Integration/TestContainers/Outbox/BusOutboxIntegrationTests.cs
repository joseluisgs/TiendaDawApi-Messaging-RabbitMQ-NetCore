using FluentAssertions;
using MassTransit;
using MassTransit.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using TiendaApi.Api.Data;

namespace TiendaApi.Tests.Integration.TestContainers.Outbox;

/// <summary>
///     P5 · Test de recuperación del outbox de EF Core: si el BROKER NO puede
///     recibir el mensaje (aquí: delivery deshabilitado = broker "caído"), la
///     fila queda PERSISTIDA en la tabla <c>OutboxMessage</c> de la MISMA base
///     que el negocio — es el corazón de "cero pérdida" (D5): al volver el
///     broker, el delivery service la envía (probado además en vivo con
///     RabbitMQ caído → levantado → entrega a los consumidores).
///     🎓 Basado en el test oficial de MassTransit (BusOutbox_Specs): el outbox
///     se escribe con el MISMO SaveChanges que el negocio → atómico.
/// </summary>
[TestFixture]
[Category("Integration")]
[NonParallelizable]
public class BusOutboxIntegrationTests {
    [OneTimeSetUp]
    public async Task OneTimeSetUp() {
        _connectionString = await AssemblyContainerFixture.CreatePostgresDatabaseAsync(DatabaseName);

        await using CatalogDbContext context = CreateContext();
        await context.Database.EnsureCreatedAsync();
    }

    [OneTimeTearDown]
    public async Task OneTimeTearDown() {
        await AssemblyContainerFixture.DropPostgresDatabaseAsync(DatabaseName);
    }

    private const string DatabaseName = "it_bus_outbox";
    private string _connectionString = string.Empty;

    private CatalogDbContext CreateContext() {
        DbContextOptions<CatalogDbContext> options = new DbContextOptionsBuilder<CatalogDbContext>()
            .UseNpgsql(_connectionString)
            .Options;
        return new CatalogDbContext(options);
    }

    [Test]
    public async Task Publicar_ConElBrokerNoDisponible_LaFilaQuedaPersistidaEnElOutbox() {
        await using ServiceProvider provider = new ServiceCollection()
            .AddLogging()
            .AddDbContext<CatalogDbContext>(o => o.UseNpgsql(_connectionString))
            .AddMassTransitTestHarness(x => {
                // Outbox de EF con delivery DESHABILITADO: el mensaje se queda en
                // la tabla (nadie intenta enviarlo al broker) — el caso exacto
                // de "broker caído" sin necesitar un contenedor RabbitMQ.
                x.AddEntityFrameworkOutbox<CatalogDbContext>(o => {
                    o.UsePostgres();
                    o.UseBusOutbox(bo => bo.DisableDeliveryService());
                    o.DisableInboxCleanupService();
                });
            })
            .BuildServiceProvider(true);

        // v8.5.11: el harness NO tiene GetTestHarness() (es API de v9); se
        // resuelve ITestHarness del contenedor y se arranca con Start().
        ITestHarness harness = provider.GetRequiredService<ITestHarness>();
        await harness.Start();

        using (IServiceScope scope = provider.CreateScope()) {
            CatalogDbContext db = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
            await db.Database.EnsureCreatedAsync();

            IPublishEndpoint endpoint = scope.ServiceProvider.GetRequiredService<IPublishEndpoint>();
            await endpoint.Publish(new BuildingBlocks.Messaging.Contracts.EnviarEmail(
                "destinatario@test.com", "Outbox", "<p>broker caido</p>", true), CancellationToken.None);

            // El commit es el que fija la fila: mismo SaveChanges que el negocio.
            await db.SaveChangesAsync();
        }

        // Segundo scope = lo que vería cualquier proceso al arrancar: la fila
        // debe estar en disco aunque el broker no haya recibido nada.
        long filas;
        await using (var conn = new NpgsqlConnection(_connectionString)) {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand("SELECT count(*) FROM \"OutboxMessage\"", conn);
            filas = Convert.ToInt64(await cmd.ExecuteScalarAsync());
        }

        filas.Should().Be(1, "el mensaje debe persistir en el outbox aunque el broker no esté disponible");
    }
}
