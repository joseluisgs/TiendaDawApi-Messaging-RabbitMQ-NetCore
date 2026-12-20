using System.Text;
using BuildingBlocks.Jwt;
using Serilog;
using Serilog.Events;
using Serilog.Extensions.Hosting;
using Serilog.Sinks.SystemConsole.Themes;
using TiendaApi.Api.Infrastructures;
using TiendaApi.Api.Projections;

// ?? Salida por pantalla igual que el monolito (patrón SerilogConfig): consola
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
    Log.Information("arrancando backup-service...");

    WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

    // Salida por Serilog (patrón del monolito: builder.Logging.AddSerilog) SIN
    // UseSerilog(): esa vía reemplaza la fábrica MEL y los ILoggerProvider del
    // DI —los que usan los tests con WebApplicationFactory— dejarían de recibir
    // los mensajes con su formato nativo.
    builder.Logging.ClearProviders();
    builder.Logging.AddSerilog(Log.Logger);

    // DiagnosticContext: lo necesita UseSerilogRequestLogging.
    builder.Services.AddSingleton(new DiagnosticContext(Log.Logger));
    builder.Services.AddSingleton<IDiagnosticContext>(sp => sp.GetRequiredService<DiagnosticContext>());

    // Infraestructura (mismas extensiones y orden que el resto de servicios).
    builder.Services.AddMvcControllers();
    builder.Services.AddApiVersioningPolicy();
    builder.Services.AddSwagger();
    builder.Services.AddMediatRHandlers();

    // ?? R6 — doble validación JWT: el MISMO código que los demás servicios.
    builder.Services.AddJwtAuthentication(builder.Configuration);

    // ?? El export lee su propia copia (Fase B · B4); el import escribe en catalog.
    builder.Services.AddServices(builder.Configuration);

    // Caché HTTP (OutputCache + Age) — solo endpoints con [OutputCache].
    builder.Services.AddOutputCacheConfig();

    // Health checks (backup no sondea dependencias: cada servicio expone el suyo).
    builder.Services.AddHealthChecks(builder.Environment);

    WebApplication app = builder.Build();

    // Fase B · B4 — BD de proyecciones (backup_db): se crea si falta y, si
    // está vacía, se importa la instantánea de catalog (backfill). No bloquea
    // el arranque si catalog no responde: se reintenta en el próximo reinicio.
    await app.InitializeProyeccionAsync(app.Environment.IsDevelopment());

    // Swagger solo en desarrollo (el servicio es privado: solo detrás del gateway).
    if (app.Environment.IsDevelopment()) {
        app.UseSwagger();
        app.UseSwaggerUI();
    }

    app.UseAuthentication();
    app.UseAuthorization();

    // Caché HTTP: antes de MapControllers; solo afecta a endpoints con [OutputCache].
    app.UseOutputCacheConfig();

    // Una línea por petición (método, ruta, estado, ms).
    app.UseSerilogRequestLogging();

    app.MapGet("/health", () => Results.Ok(new { status = "ok", service = "backup" }));
    app.MapHealthEndpoint();
    app.MapControllers();

    Log.Information("=================================================================");
    Log.Information("backup-service · Export/import (zip, json, csv)");
    Log.Information("=================================================================");
    Log.Information("URL:      {Urls}", builder.Configuration["Urls"]);
    Log.Information("PUBLICO:  /api/v1/backup/{export|import|formatos} (ADMIN)");
    Log.Information("BD:       backup_db — proyección de catalog (Fase B · B4)");
    Log.Information("REFIT:    catalog (backfill + endpoints internos de import)");
    Log.Information("BUS:      escucha Proyectar{Producto,Categoria,Proveedor} en backup_db");
    Log.Information("=================================================================");

    app.Run();
} catch (Exception ex) {
    Log.Fatal(ex, "backup-service terminó inesperadamente");
} finally {
    Log.CloseAndFlush();
}
