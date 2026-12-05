using BuildingBlocks.Messaging.Contracts;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using TiendaApi.Api.Data;

namespace TiendaApi.Api.Projections;

/// <summary>
///     Consumidor que mantiene las proyecciones de GraphQL a partir de los
///     eventos de <b>catalog</b> (Fase B · B1).
///     🎓 Es el otro lado del contrato: catalog publica el estado completo
///     (event-carried state transfer) y aquí se hace un <c>upsert</c> por clave.
///     🎓 Alta, modificación y borrado lógico son el MISMO camino: se asignan los
///     campos del mensaje y se guarda. No se borra nunca la fila, porque las
///     queries filtran por <c>IsDeleted</c> (mismo criterio que el dueño).
///     🎓 At-least-once: si el broker entrega dos veces, el upsert es
///     idempotente (mismo estado final) — ver doc/39 §39.11.
/// </summary>
public class CatalogoProyeccionConsumer(
    ProyeccionDbContext dbContext,
    ILogger<CatalogoProyeccionConsumer> logger
) : IConsumer<ProyectarProducto>
    , IConsumer<ProyectarCategoria>
    , IConsumer<ProyectarProveedor> {
    /// <inheritdoc />
    public async Task Consume(ConsumeContext<ProyectarProducto> context) {
        ProyectarProducto mensaje = context.Message;

        ProductoProyeccion? fila = await dbContext.Productos
            .FirstOrDefaultAsync(p => p.Id == mensaje.Id, context.CancellationToken);

        if (fila is null) {
            fila = new ProductoProyeccion { Id = mensaje.Id };
            dbContext.Productos.Add(fila);
        }

        fila.Nombre = mensaje.Nombre;
        fila.Descripcion = mensaje.Descripcion;
        fila.Precio = mensaje.Precio;
        fila.Stock = mensaje.Stock;
        fila.Imagen = mensaje.Imagen;
        fila.CategoriaId = mensaje.CategoriaId;
        fila.CategoriaNombre = mensaje.CategoriaNombre;
        fila.ProveedorCodigo = mensaje.ProveedorCodigo;
        fila.ProveedorNombre = mensaje.ProveedorNombre;
        fila.IsDeleted = mensaje.IsDeleted;
        fila.CreatedAt = mensaje.CreatedAt;
        fila.UpdatedAt = mensaje.UpdatedAt;

        await dbContext.SaveChangesAsync(context.CancellationToken);
        logger.LogDebug("Proyección GraphQL: producto {Id} '{Nombre}' (borrado={Borrado})",
            mensaje.Id, mensaje.Nombre, mensaje.IsDeleted);
    }

    /// <inheritdoc />
    public async Task Consume(ConsumeContext<ProyectarCategoria> context) {
        ProyectarCategoria mensaje = context.Message;

        CategoriaProyeccion? fila = await dbContext.Categorias
            .FirstOrDefaultAsync(c => c.Id == mensaje.Id, context.CancellationToken);

        if (fila is null) {
            fila = new CategoriaProyeccion { Id = mensaje.Id };
            dbContext.Categorias.Add(fila);
        }

        fila.Nombre = mensaje.Nombre;
        fila.Descripcion = mensaje.Descripcion;
        fila.IsDeleted = mensaje.IsDeleted;
        fila.CreatedAt = mensaje.CreatedAt;
        fila.UpdatedAt = mensaje.UpdatedAt;

        await dbContext.SaveChangesAsync(context.CancellationToken);
        logger.LogDebug("Proyección GraphQL: categoría {Id} '{Nombre}'",
            mensaje.Id, mensaje.Nombre);
    }

    /// <inheritdoc />
    public async Task Consume(ConsumeContext<ProyectarProveedor> context) {
        ProyectarProveedor mensaje = context.Message;

        ProveedorProyeccion? fila = await dbContext.Proveedores
            .FirstOrDefaultAsync(p => p.Codigo == mensaje.Codigo, context.CancellationToken);

        if (fila is null) {
            fila = new ProveedorProyeccion { Codigo = mensaje.Codigo };
            dbContext.Proveedores.Add(fila);
        }

        fila.Nombre = mensaje.Nombre;
        fila.Descripcion = mensaje.Descripcion;
        fila.Contacto = mensaje.Contacto;
        fila.IsDeleted = mensaje.IsDeleted;
        fila.CreatedAt = mensaje.CreatedAt;
        fila.UpdatedAt = mensaje.UpdatedAt;

        await dbContext.SaveChangesAsync(context.CancellationToken);
        logger.LogDebug("Proyección GraphQL: proveedor {Codigo}", mensaje.Codigo);
    }
}
