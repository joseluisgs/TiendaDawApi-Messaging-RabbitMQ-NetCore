using BuildingBlocks.Http;
using BuildingBlocks.Messaging;
using MassTransit;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;
using Refit;
using Serilog;
using TiendaApi.Api.Services.Catalog;
using TiendaApi.Api.Services.Identity;

namespace TiendaApi.Api.Infrastructures;

/// <summary>
///     Registra los servicios de <b>orders</b> y sus conexiones con otros microservicios.
/// </summary>
public static class ServicesConfig {
    /// <summary>
    ///     Registra los clients Refit (R4 — REST con Refit): direcciones por
    ///     configuración (<c>Services:*</c>) — en Docker, el nombre del contenedor;
    ///     en desarrollo, localhost.
    /// </summary>
    /// <param name="services">Colección de servicios.</param>
    /// <param name="configuration">Configuración (direcciones en Services:*).</param>
    /// <returns>IServiceCollection.</returns>
    public static IServiceCollection AddServices(this IServiceCollection services, IConfiguration configuration) {
        Log.Information("Registrando servicios de orders...");

        // ?? Conexiones con otros servicios (REST con Refit).
        services.AddRefitClient<ICatalogApi>()
            .ConfigureHttpClient(c => c.BaseAddress =
                new Uri(configuration["Services:Catalog"] ?? "http://localhost:5105"))
            .AddTiendaResilience();

        services.AddRefitClient<IUsersApi>()
            .ConfigureHttpClient(c => c.BaseAddress =
                new Uri(configuration["Services:Identity"] ?? "http://localhost:5101"))
            .AddTiendaResilience();

        // P2 · Mensajería: los avisos de email van por el BUS (RabbitMQ +
        // MassTransit) — ya no hay client Refit contra email-service.
        services.AddTiendaMessaging(configuration, x => {
            // P5 - Outbox MongoDB: la fila del outbox se escribe junto al negocio
            // (replSet de P1) y el delivery service la envia al broker despues.
            x.AddMongoDbOutbox(o => {
                o.QueryDelay = TimeSpan.FromSeconds(1);
                o.ClientFactory(p => p.GetRequiredService<IMongoClient>());
                o.DatabaseFactory(p => p.GetRequiredService<IMongoDatabase>());
                o.UseBusOutbox();
            });
        });

        return services;
    }
}
