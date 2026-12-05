using BuildingBlocks.Messaging.Contracts;
using CSharpFunctionalExtensions;
using MassTransit;
using MediatR;
using Microsoft.AspNetCore.OutputCaching;
using Serilog;
using TiendaApi.Api.Data;
using TiendaApi.Api.Errors;
using TiendaApi.Api.Errors.Productos;
using TiendaApi.Api.MediatR.Productos.Notifications;
using TiendaApi.Api.Models;
using TiendaApi.Api.Repositories.Productos;
using TiendaApi.Api.Services.Cache;
using TiendaApi.Api.Services.Productos;

using TiendaApi.Api.Projections;
namespace TiendaApi.Api.MediatR.Productos.Commands;

/// <summary>
///     Comando para eliminar un producto.
/// </summary>
public record DeleteProductoCommand(long Id)
    : IRequest<UnitResult<DomainError>>;

/// <summary>
///     Handler del comando DeleteProductoCommand.
/// </summary>
public class DeleteProductoCommandHandler(
    IProductoRepository repository,
    IPublishEndpoint publishEndpoint,
    CatalogDbContext dbContext,
    IMediator mediator,
    ICacheService cacheService,
    IOutputCacheStore outputCacheStore)
    : IRequestHandler<DeleteProductoCommand, UnitResult<DomainError>> {
    /// <inheritdoc />
    public async Task<UnitResult<DomainError>> Handle(
        DeleteProductoCommand request, CancellationToken cancellationToken) {
        Producto? producto = await repository.FindByIdAsync(request.Id);
        if (producto is null) {
            return UnitResult.Failure<DomainError>(ProductoError.NotFound(request.Id));
        }

        long categoriaId = producto.CategoriaId;

        if (producto.IsLocalImage() && !string.IsNullOrWhiteSpace(producto.Imagen)) {
            // 🎓 El fichero vive en storage (dueño): se le pide borrarlo por el BUS
            // (P3 · RabbitMQ). Si el broker no responde, el producto se elimina
            // igual (mejor esfuerzo); si el mensaje sale, el consumidor de storage
            // lo borra aunque catalog falle después (el borrado es idempotente).
            try {
                await publishEndpoint.Publish(new BorrarArchivo(producto.Imagen));
                // P5: persiste la fila del outbox (el delivery service la enviara al broker).
                await dbContext.SaveChangesAsync();
            } catch (Exception ex) {
                Log.Warning(ex, "el bus no disponible: no se publicó el borrado de la imagen {Imagen} del producto {Id}",
                    producto.Imagen, request.Id);
            }
        }

        await repository.DeleteAsync(request.Id);

        // 🎓 Orden correcto: PRIMERO replicar (Publish → sync a MongoDB), DESPUÉS invalidar.
        await mediator.Publish(new ProductoEliminadoNotification(request.Id), cancellationToken);
        await publishEndpoint.Publish(CatalogoProyeccion.De(producto, isDeleted: true), cancellationToken);

        await cacheService.RemoveAsync($"productos:{request.Id}");
        await cacheService.RemoveAsync($"productos:categoria:{categoriaId}");
        await outputCacheStore.EvictByTagAsync("productos", cancellationToken);
        ProductoService.InvalidatePagedCache();

        return UnitResult.Success<DomainError>();
    }
}
