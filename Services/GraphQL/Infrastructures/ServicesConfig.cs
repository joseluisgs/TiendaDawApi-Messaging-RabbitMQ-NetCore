using BuildingBlocks.Http;
using BuildingBlocks.Messaging;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Refit;
using Serilog;
using TiendaApi.Api.Data;
using TiendaApi.Api.Projections;
using TiendaApi.Api.Services.Catalog;
using TiendaApi.Api.Services.Orders;

namespace TiendaApi.Api.Infrastructures;

/// <summary>
///     Registra los services Refit del BFF GraphQL y su propagación de autenticación.
///     🎓 R4 — GraphQL no tiene BD: todo lo consulta por REST a los dueños. Los
///     endpoints de usuarios y pedidos exigen ADMIN, así que el JWT del llamante
///     viaja en la cabecera (mismo criterio que statistics y backup).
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
        Log.Information("Registrando servicios de GraphQL (BFF)...");

        // Contexto HTTP para propagar el JWT del llamante (pedidos exige ADMIN).
        services.AddHttpContextAccessor();
        services.AddTransient<AuthorizationForwardingHandler>();

        services.AddRefitClient<ICatalogApi>()
            .ConfigureHttpClient(c => c.BaseAddress =
                new Uri(configuration["Services:Catalog"] ?? "http://localhost:5105"))
            .AddHttpMessageHandler<AuthorizationForwardingHandler>()
            .AddTiendaResilience();

        services.AddRefitClient<IOrdersApi>()
            .ConfigureHttpClient(c => c.BaseAddress =
                new Uri(configuration["Services:Orders"] ?? "http://localhost:5106"))
            .AddHttpMessageHandler<AuthorizationForwardingHandler>()
            .AddTiendaResilience();

        // ── Fase B · B1: la proyección local ───────────────────────────────
        // 🎓 GraphQL pasa de "BFF sin BD" a leer sus propias copias de catalog
        // (productos y categorías): la BD es graphql_db en el mismo PostgreSQL
        // y la crea el propio servicio con EnsureCreated (patrón del repo).
        string connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? "Host=localhost;Database=graphql_db;Username=admin;Password=admin123";
        services.AddDbContext<ProyeccionDbContext>(options => options.UseNpgsql(connectionString));
        services.AddScoped<IProyeccionRepository, ProyeccionRepository>();

        // 🎓 Consumidor del bus: mantiene las proyecciones viva con los eventos
        // Proyectar{Producto,Categoria,Proveedor} que publica catalog y con
        // ProyectarPedido, que publica orders (Fase B · B2).
        // Los endpoints se declaran a mano para fijar ConcurrentMessageLimit = 1:
        // una proyección es un espejo y necesita el ORDEN del emisor (procesar en
        // paralelo dos eventos del mismo registro producía un choque de clave
        // primaria y, peor aún, el evento viejo pisando al nuevo).
        services.AddTiendaMessaging(configuration, cfg => {
            cfg.AddConsumer<CatalogoProyeccionConsumer>(c => c.ConcurrentMessageLimit = 1);
            cfg.AddConsumer<PedidosProyeccionConsumer>(c => c.ConcurrentMessageLimit = 1);
        });

        return services;
    }
}
