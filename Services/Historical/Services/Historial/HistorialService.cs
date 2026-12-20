using BuildingBlocks.Messaging.Contracts;
using CSharpFunctionalExtensions;
using MassTransit;
using TiendaApi.Api.Dtos.Historial;
using TiendaApi.Api.Errors;
using TiendaApi.Api.Repositories.Historial;

namespace TiendaApi.Api.Services.Historial;

/// <inheritdoc />
/// <remarks>
///     🎓 Consistencia eventual en un almacén de series: la existencia del producto
///     la certifica el dueño (catalog) ANTES de llamar — aquí solo se sirve
///     Cassandra como dato derivado. Se validan los parámetros (rango de fechas,
///     límite) y "sin puntos" = lista vacía.
///     🎓 Fase B (slice del histórico): además de guardar el punto, publica
///     <c>ProyectarPrecio</c> para que statistics mantenga su copia de las
///     series — mejor esfuerzo, sin outbox (historical no tiene BD relacional).
/// </remarks>
public class HistorialService(
    IHistorialRepository historialRepository,
    IPublishEndpoint publishEndpoint,
    ILogger<HistorialService> logger) : IHistorialService {
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<HistorialPrecioDto>, DomainError>> GetHistorialPreciosAsync(
        long productoId, DateTime? desde, DateTime? hasta, int limit) {
        if (desde.HasValue && hasta.HasValue && desde.Value > hasta.Value) {
            return Result.Failure<IReadOnlyList<HistorialPrecioDto>, DomainError>(
                new ValidationError(
                    "El rango de fechas no puede estar invertido",
                    new Dictionary<string, string[]> { ["desde"] = ["No puede ser posterior a 'hasta'"] }));
        }

        int limitEfectivo = Math.Clamp(limit, 1, 200);

        try {
            IReadOnlyList<HistorialPrecioDto> serie = await historialRepository.GetHistorialPreciosAsync(
                productoId, desde, hasta, limitEfectivo);
            return Result.Success<IReadOnlyList<HistorialPrecioDto>, DomainError>(serie);
        } catch (Exception ex) {
            logger.LogWarning(ex,
                "Cassandra no disponible: el historial del producto {Id} responde vacio (modo degradado)", productoId);
            return Result.Success<IReadOnlyList<HistorialPrecioDto>, DomainError>(Array.Empty<HistorialPrecioDto>());
        }
    }

    /// <inheritdoc />
    public async Task<UnitResult<DomainError>> RegistrarVistaAsync(long usuarioId, long productoId,
        string nombreProducto) {
        if (string.IsNullOrWhiteSpace(nombreProducto)) {
            return UnitResult.Failure<DomainError>(
                ValidationError.Create("El nombre del producto es obligatorio para denormalizar el feed"));
        }

        try {
            // El nombre se copia a la fila (denormalización): el feed no hará cruces.
            await historialRepository.RegistrarVistaAsync(usuarioId, productoId, nombreProducto);
        } catch (Exception ex) {
            logger.LogWarning(ex,
                "Cassandra: no se pudo registrar la vista del producto {Id} por el usuario {UsuarioId} (modo degradado)",
                productoId, usuarioId);
        }

        return UnitResult.Success<DomainError>();
    }

    /// <inheritdoc />
    public async Task<UnitResult<DomainError>> RegistrarPrecioAsync(long productoId, decimal precio) {
        if (productoId <= 0) {
            return UnitResult.Failure<DomainError>(
                ValidationError.Create("El identificador del producto no es válido"));
        }

        if (precio < 0) {
            return UnitResult.Failure<DomainError>(
                ValidationError.Create("El precio no puede ser negativo"));
        }

        // El instante lo genera el servicio: es a la vez la clave del punto en
        // Cassandra y la clave (ProductoId, Fecha) de la copia de statistics.
        DateTime fecha = DateTime.UtcNow;

        try {
            // Dual-write (Q-A serie del producto + Q-C bucket del día), el MISMO
            // camino que el repositorio del monolito. Mejor esfuerzo: si Cassandra
            // está caído, el alta/cambio de precio del consumidor no debe fallar
            // (misma filosofía degradada que PrecioHistoricoHandler).
            await historialRepository.RegistrarPrecioAsync(productoId, precio, fecha);
        } catch (Exception ex) {
            logger.LogWarning(ex,
                "Cassandra: no se pudo registrar el precio {Precio} del producto {Id} (modo degradado)",
                precio, productoId);
            // Si no se guardó, NO se publica: la copia nunca debe tener un punto
            // que la fuente no tenga.
            return UnitResult.Success<DomainError>();
        }

        // Fase B · slice del histórico: publica el punto para la copia de
        // statistics. MEJOR ESFUERZO y solo si el punto quedó guardado —
        // historical no tiene outbox (Cassandra no lo soporta en MassTransit),
        // así que un fallo de publicación deja la copia stale hasta el siguiente
        // punto, igual que el resto de decisiones degradadas de este servicio.
        try {
            await publishEndpoint.Publish(new ProyectarPrecio(productoId, precio, fecha));
        } catch (Exception ex) {
            logger.LogWarning(ex,
                "No se pudo publicar ProyectarPrecio del producto {Id} (copia de statistics stale hasta el próximo punto)",
                productoId);
        }

        return UnitResult.Success<DomainError>();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<VistaFeedDto>> GetFeedVistasAsync(long usuarioId, int limit) {
        int limitEfectivo = Math.Clamp(limit, 1, 100);

        try {
            return await historialRepository.GetFeedVistasAsync(usuarioId, limitEfectivo);
        } catch (Exception ex) {
            logger.LogWarning(ex,
                "Cassandra no disponible: el feed del usuario {UsuarioId} responde vacio (modo degradado)", usuarioId);
            return Array.Empty<VistaFeedDto>();
        }
    }
}
