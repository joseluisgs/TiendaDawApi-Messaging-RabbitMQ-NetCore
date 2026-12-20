using BuildingBlocks.Http;
using BuildingBlocks.Messaging;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Refit;
using Serilog;
using TiendaApi.Api.Data;
using TiendaApi.Api.Projections;
using TiendaApi.Api.Services.Catalog;
using TiendaApi.Api.Services.Estadisticas;
using TiendaApi.Api.Services.Historial;
using TiendaApi.Api.Services.Identity;
using TiendaApi.Api.Services.Orders;

namespace TiendaApi.Api.Infrastructures;

/// <summary>
///     Registra los servicios de <b>statistics</b> y sus conexiones con otros microservicios.
///     🎓 Historia de statistics en la serie: nació SIN base de datos (R5) y
///     TODO lo preguntaba por Refit. La Fase B le añade <c>statistics_db</c>
///     con sus COPIAS de lectura: catálogo (B3) y pedidos + usuarios (B4 ·
///     slice pedidos y usuarios). Los clients Refit que quedan (catalog,
///     orders, identity) ya solo se usan para el <b>backfill</b> de arranque;
///     el histórico de precios sigue yendo a historical en cada consulta (no
///     publica eventos).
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
        Log.Information("Registrando servicios de statistics...");

        // Contexto HTTP para propagar el JWT del llamante (lo necesita el
        // histórico de historical; las rutas de backfill son anónimas).
        services.AddHttpContextAccessor();
        services.AddTransient<AuthorizationForwardingHandler>();

        // ?? Clients Refit: SOLO backfill (instantánea al arranque) + histórico.
        services.AddRefitClient<ICatalogApi>()
            .ConfigureHttpClient(c => c.BaseAddress =
                new Uri(configuration["Services:Catalog"] ?? "http://localhost:5105"))
            .AddHttpMessageHandler<AuthorizationForwardingHandler>()
            .AddTiendaResilience();

        services.AddRefitClient<IUsersApi>()
            .ConfigureHttpClient(c => c.BaseAddress =
                new Uri(configuration["Services:Identity"] ?? "http://localhost:5101"))
            .AddHttpMessageHandler<AuthorizationForwardingHandler>()
            .AddTiendaResilience();

        services.AddRefitClient<IOrdersApi>()
            .ConfigureHttpClient(c => c.BaseAddress =
                new Uri(configuration["Services:Orders"] ?? "http://localhost:5106"))
            .AddHttpMessageHandler<AuthorizationForwardingHandler>()
            .AddTiendaResilience();

        services.AddRefitClient<IHistorialApi>()
            .ConfigureHttpClient(c => c.BaseAddress =
                new Uri(configuration["Services:Historical"] ?? "http://localhost:5103"))
            .AddHttpMessageHandler<AuthorizationForwardingHandler>()
            .AddTiendaResilience();

        // ── Fase B · B3: la proyección local ───────────────────────────────
        // 🎓 Statistics pasa de "agregar al vuelo por Refit" a leer sus propias
        // copias de catalog (productos, categorías y proveedores): la BD es
        // statistics_db en el mismo PostgreSQL y la crea el propio servicio con
        // EnsureCreated (patrón del repo). El ICatalogApi de arriba sigue vivo:
        // es el cliente que usa el backfill para importar la instantánea.
        string connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? "Host=localhost;Database=statistics_db;Username=admin;Password=admin123";
        services.AddDbContext<ProyeccionDbContext>(options => options.UseNpgsql(connectionString));
        services.AddScoped<IProyeccionRepository, ProyeccionRepository>();

        // 🎓 Consumidor del bus: recibe los MISMOS eventos de catalog que
        // graphql, pero en SU cola (estadisticas-proyeccion): el exchange es un
        // fanout y cada servicio tiene la suya. ConcurrentMessageLimit = 1
        // porque una proyección es un espejo y necesita el ORDEN del emisor
        // (el porqué, medido en B2: ver doc/39 §39.13.2).
        services.AddTiendaMessaging(configuration,
            cfg => cfg.AddConsumer<EstadisticasProyeccionConsumer>(c => c.ConcurrentMessageLimit = 1));

        // Fachada interna (dominio de este servicio).
        services.AddScoped<IEstadisticasService,
            EstadisticasService>();

        return services;
    }
}
