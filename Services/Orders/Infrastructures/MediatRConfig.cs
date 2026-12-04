using Serilog;

namespace TiendaApi.Api.Infrastructures;

/// <summary>
///     Extensiones de configuración para MediatR.
/// </summary>
public static class MediatRConfig {
    /// <summary>
    ///     Registra todos los handlers CQRS y de notificaciones del ensamblado.
    /// </summary>
    public static IServiceCollection AddMediatRHandlers(this IServiceCollection services) {
        Log.Information("📨 Registrando MediatR — CQRS Handlers y Notification Handlers...");
        services.AddMediatR(cfg => {
            cfg.RegisterServicesFromAssemblyContaining<Program>();
            // P5 · transacción única de MongoDB para los Commands: negocio y
            // outbox comparten el mismo commit (patrón del Sample-Outbox oficial
            // de MassTransit). Las queries quedan fuera (el behavior solo
            // envuelve peticiones que terminan en "Command").
            cfg.AddOpenBehavior(typeof(TransactionBehavior<,>));
        });
        return services;
    }
}
