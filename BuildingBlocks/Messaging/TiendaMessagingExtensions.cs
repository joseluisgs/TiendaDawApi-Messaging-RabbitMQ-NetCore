using MassTransit;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace BuildingBlocks.Messaging;

/// <summary>
///     Registro compartido de MassTransit con RabbitMQ (patrón espejo de
///     <c>AddTiendaResilience()</c>: una única configuración del bus para todos
///     los servicios, en lugar de repetirla en cada <c>Program.cs</c>).
///     Solo registra el bus: los consumidores los aporta cada servicio a través
///     del parámetro <c>configure</c> (P2+), y el gateway / servicios que no
///     publican ni consumen simplemente NO llaman a esta extensión.
/// </summary>
public static class TiendaMessagingExtensions {
    /// <summary>
    ///     Añade MassTransit con transporte RabbitMQ usando la sección
    ///     <c>Messaging</c>. Falla al arrancar si falta la sección o el Host
    ///     (mejor morir en el arranque que operar sin broker).
    ///     <list type="bullet">
    ///     <item>Endpoints por convención kebab-case (un queue por consumidor).</item>
    ///     <item>Reintentos con backoff exponencial (3 intentos: 1s → 30s).</item>
    ///     <item>Al agotar los reintentos el mensaje va a la cola <c>_error</c>
    ///     nativa de MassTransit (dead-letter) — se puede inspeccionar y
    ///     reenviar, no se pierde.</item>
    ///     </list>
    /// </summary>
    /// <param name="services">Contenedor de DI del servicio.</param>
    /// <param name="configuration">Configuración de la app (lee la sección <c>Messaging</c>).</param>
    /// <param name="configure">
    ///     Registro de consumidores del servicio
    ///     (p.ej. <c>x => x.AddConsumer&lt;EmailConsumer&gt;()</c>). También es el
    ///     sitio de registrar el outbox/inbox de EF si el servicio lo usa
    ///     (D11: <c>x.AddEntityFrameworkOutbox&lt;TDbContext&gt;(o =&gt; o.UseSqlite())</c>
    ///     + el callback de endpoint con <c>UseEntityFrameworkOutbox</c>).
    /// </param>
    public static IServiceCollection AddTiendaMessaging(this IServiceCollection services,
        IConfiguration configuration, Action<IBusRegistrationConfigurator>? configure = null) {
        MessagingSettings settings = configuration.GetSection(MessagingSettings.SectionName).Get<MessagingSettings>()
            ?? throw new InvalidOperationException(
                $"Falta la sección '{MessagingSettings.SectionName}' en la configuración (p.ej. Host=rabbitmq://localhost).");
        if (string.IsNullOrWhiteSpace(settings.Host))
            throw new InvalidOperationException(
                $"'{MessagingSettings.SectionName}:Host' no puede estar vacío (p.ej. rabbitmq://localhost).");

        services.AddMassTransit(x => {
            // Colas por convención kebab-case: "EmailConsumer" -> "email".
            x.SetKebabCaseEndpointNameFormatter();

            // Los servicios registran aquí sus consumidores (P2+).
            configure?.Invoke(x);

            x.UsingRabbitMq((context, cfg) => {
                cfg.Host(settings.Host, h => {
                    h.Username(settings.Username);
                    h.Password(settings.Password);
                });

                // Backoff exponencial: 3 reintentos (1s, 2s, 4s... hasta 30s).
                // Agotados -> cola _error (dead-letter) nativa del transporte.
                cfg.UseMessageRetry(r => r.Exponential(3,
                    TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(5)));

                // Un receive endpoint (cola) por consumidor registrado, por convención.
                cfg.ConfigureEndpoints(context);
            });
        });

        return services;
    }
}
