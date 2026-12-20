using System.Text;
using MassTransit;
using Serilog;
using Serilog.Events;
using Serilog.Extensions.Hosting;
using Serilog.Sinks.SystemConsole.Themes;
using BuildingBlocks.Messaging;
using Microsoft.EntityFrameworkCore;
using TiendaApi.Api.Consumers;
using TiendaApi.Api.Data;
using TiendaApi.Api.Infrastructures;

// 📺 Salida por pantalla igual que el monolito (patrón SerilogConfig): consola
// con template legible y filtros para que el mensaje del servicio no se pierda
// en el ruido de hosting.
Console.OutputEncoding = Encoding.UTF8;

Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
    .MinimumLevel.Override("Microsoft.Hosting.Lifetime", LogEventLevel.Information)
    .WriteTo.Console(
        outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj}{NewLine}{Exception}",
        theme: AnsiConsoleTheme.Code)
    .CreateLogger();

try {
    Log.Information("arrancando email-service...");

    WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

    // Salida por Serilog (patrón del monolito: builder.Logging.AddSerilog) SIN
    // UseSerilog(): esa vía reemplaza la fábrica MEL y los ILoggerProvider del
    // DI —los que usan los tests con WebApplicationFactory (aquí Email.Tests
    // capta los logs de la cola)— dejarían de recibir los mensajes con su
    // formato nativo. ClearProviders: fuera los providers MEL por defecto
    // (console/debug) para que no dupliquen la consola.
    builder.Logging.ClearProviders();
    builder.Logging.AddSerilog(Log.Logger);

    // DiagnosticContext: lo necesita UseSerilogRequestLogging (en el monolito lo
    // registra UseSerilog; aquí, a mano, para no tocar la fábrica MEL).
    builder.Services.AddSingleton(new DiagnosticContext(Log.Logger));
    builder.Services.AddSingleton<IDiagnosticContext>(sp => sp.GetRequiredService<DiagnosticContext>());

    // Microservicio email: cola de envío SMTP (mejor esfuerzo). La API interna
    // POST /internal/emails se borró en P7: los avisos llegan por el bus y
    // el BackgroundService mueve la cola con Polly.
    builder.Services.AddEmail(builder.Environment);

    // D11 · INBOX de MassTransit (SQLite): deduplica por MessageId — un
    // mensaje repetido NO se procesa dos veces (antes: dos emails al usuario).
    string inbox = builder.Configuration.GetConnectionString("DefaultConnection")
        ?? "Data Source=email-inbox.db";
    builder.Services.AddDbContext<EmailDbContext>(options => options.UseSqlite(inbox));

    // P2 · El consumidor del bus: recibe EnviarEmail (RabbitMQ) y lo encola en
    // el Channel que ya consume el EmailBackgroundService (cola SMTP).
    // D11 · el inbox se aplica EN EL ENDPOINT del consumidor (callback con el
    // IRegistrationContext): sin eso, las tablas existen pero no deduplican.
    builder.Services.AddTiendaMessaging(builder.Configuration, x => {
        x.AddConsumer<EnviarEmailConsumer>().Endpoint(e =>
            e.AddConfigureEndpointCallback((context, configurator) =>
                configurator.UseEntityFrameworkOutbox<EmailDbContext>(context)));
        x.AddEntityFrameworkOutbox<EmailDbContext>(o => o.UseSqlite());
    });
    builder.Services.AddControllers();

    WebApplication app = builder.Build();

    // Crea las tablas del inbox si faltan (sin migraciones, patrón del repo).
    // En desarrollo se recrea: cada arranque empieza con la ventana de
    // deduplicación limpia.
    using (IServiceScope scope = app.Services.CreateScope()) {
        EmailDbContext db = scope.ServiceProvider.GetRequiredService<EmailDbContext>();
        if (app.Environment.IsDevelopment()) {
            await db.Database.EnsureDeletedAsync();
        }

        await db.Database.EnsureCreatedAsync();
    }

    app.UseAuthorization();

    // 📺 Una línea por petición (método, ruta, estado, ms): lo que se ejecuta.
    app.UseSerilogRequestLogging();

    app.MapGet("/health", () => Results.Ok(new { status = "ok", service = "email" }));
    app.MapControllers();

    Log.Information("=================================================================");
    Log.Information("email-service · Cola de envío SMTP (mejor esfuerzo)");
    Log.Information("=================================================================");
    Log.Information("URL:         {Urls}", builder.Configuration["Urls"]);
    Log.Information("BUS:         consume EnviarEmail de RabbitMQ (inbox dedup por MessageId) y lo encola para el BackgroundService");
    Log.Information("BD:          email-inbox.db (SQLite) — solo el inbox de MassTransit (D11)");
    Log.Information("CONSUMIDORES: identity (bienvenida) · orders (5 avisos) · catalog (producto, reporte)");
    Log.Information("=================================================================");

    app.Run();
} catch (Exception ex) {
    Log.Fatal(ex, "email-service terminó inesperadamente");
} finally {
    Log.CloseAndFlush();
}

/// <summary>
///     Exposición del tipo <c>Program</c> para que WebApplicationFactory&lt;Program&gt;
///     pueda arrancar el servicio en los tests de integración.
/// </summary>
public partial class Program { }
