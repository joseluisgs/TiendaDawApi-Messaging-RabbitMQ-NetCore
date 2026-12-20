using BuildingBlocks.Http;
using BuildingBlocks.Messaging;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Refit;
using Serilog;
using TiendaApi.Api.Data;
using TiendaApi.Api.Projections;
using TiendaApi.Api.Services.Backup;
using TiendaApi.Api.Services.Catalog;

namespace TiendaApi.Api.Infrastructures;

/// <summary>
///     Registra los servicios de <b>backup</b>, su proyección local y su
///     conexión con catalog.
///     🎓 Backup era uno de los agregadores SIN base de datos (R5): el export
///     leía por Refit las rutas públicas de catalog en CADA descarga. La Fase B
///     (B4) le añade <c>backup_db</c> con su COPIA de lectura, alimentada por
///     los eventos del bus; el <b>import</b> sigue escribiendo en los endpoints
///     internos de catalog — el upsert y la validación los hace el dueño.
/// </summary>
public static class ServicesConfig {
    /// <summary>
    ///     Registra el client Refit (R4 — REST con Refit): dirección por
    ///     configuración (<c>Services:Catalog</c>) — en Docker, el nombre del
    ///     contenedor; en desarrollo, localhost.
    ///     🎓 Solo quedan dos usos: el <b>backfill</b> (instantánea al arrancar)
    ///     y el <b>import</b>. El JWT ya no se reenvía: el export lee la copia
    ///     local y las rutas que se llaman son anónimas (públicas o internas).
    /// </summary>
    /// <param name="services">Colección de servicios.</param>
    /// <param name="configuration">Configuración (dirección en Services:*).</param>
    /// <returns>IServiceCollection.</returns>
    public static IServiceCollection AddServices(this IServiceCollection services, IConfiguration configuration) {
        Log.Information("Registrando servicios de backup...");

        services.AddRefitClient<ICatalogApi>()
            .ConfigureHttpClient(c => c.BaseAddress =
                new Uri(configuration["Services:Catalog"] ?? "http://localhost:5105"))
            .AddTiendaResilience();

        // ── Fase B · B4: la proyección local ───────────────────────────────
        // 🎓 Backup pasa de "leer por Refit en cada export" a leer su propia
        // copia de catalog (productos, categorías y proveedores): la BD es
        // backup_db en el mismo PostgreSQL y la crea el propio servicio con
        // EnsureCreated (patrón del repo). El ICatalogApi de arriba sigue
        // vivo: backfill + import.
        string connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? "Host=localhost;Database=backup_db;Username=admin;Password=admin123";
        services.AddDbContext<ProyeccionDbContext>(options => options.UseNpgsql(connectionString));
        services.AddScoped<IProyeccionRepository, ProyeccionRepository>();

        // 🎓 Consumidor del bus: recibe los MISMOS eventos de catalog que
        // graphql y statistics, pero en SU cola (backup-proyeccion): el
        // exchange es un fanout y cada servicio tiene la suya.
        // ConcurrentMessageLimit = 1 porque una proyección es un espejo y
        // necesita el ORDEN del emisor (medido en B2: ver doc/39 §39.13.2).
        services.AddTiendaMessaging(configuration,
            cfg => cfg.AddConsumer<BackupProyeccionConsumer>(c => c.ConcurrentMessageLimit = 1));

        // Fachada interna (dominio de este servicio).
        services.AddScoped<IBackupService, BackupService>();

        return services;
    }
}
