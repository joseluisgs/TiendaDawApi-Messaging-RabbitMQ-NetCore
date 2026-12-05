using BuildingBlocks.Messaging.Contracts;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using TiendaApi.Api.Data;

namespace TiendaApi.Api.Projections;

/// <summary>
///     Consumidor que mantiene las proyecciones de Statistics a partir de los
///     eventos de <b>catalog</b> (Fase B · B3).
///     🎓 Es el otro lado del contrato: catalog publica el estado completo
///     (event-carried state transfer) y aquí se hace un <c>upsert</c> por clave.
///     🎓 <b>Cola propia</b>: el exchange del mensaje es un fanout, así que
///     graphql y statistics reciben cada evento POR SEPARADO (una cola por
///     servicio: <c>catalogo-proyeccion</c> y <c>estadisticas-proyeccion</c>).
///     Si compartieran cola competirían entre ellos y cada proyección recibiría
///     a medias los eventos.
///     🎓 Alta, modificación y borrado lógico son el MISMO camino: se asignan
///     los campos del mensaje y se guarda. No se borra nunca la fila, porque
///     los lectores filtran por <c>IsDeleted</c> (mismo criterio que el dueño).
///     🎓 At-least-once: si el broker entrega dos veces, el upsert es
///     idempotente (mismo estado final) — ver doc/39 §39.11.
/// </summary>
public class EstadisticasProyeccionConsumer(
    ProyeccionDbContext dbContext,
    ILogger<EstadisticasProyeccionConsumer> logger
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

        // Solo los campos que cruza la calculadora de estadísticas (el resto
        // viajan en el evento pero aquí no se consultan: ver el porqué en
        // ProyeccionDbContext).
        fila.Nombre = mensaje.Nombre;
        fila.Precio = mensaje.Precio;
        fila.Stock = mensaje.Stock;
        fila.CategoriaId = mensaje.CategoriaId;
        fila.ProveedorCodigo = mensaje.ProveedorCodigo;
        fila.IsDeleted = mensaje.IsDeleted;
        fila.CreatedAt = mensaje.CreatedAt;
        fila.UpdatedAt = mensaje.UpdatedAt;

        await dbContext.SaveChangesAsync(context.CancellationToken);
        logger.LogDebug("Proyección statistics: producto {Id} '{Nombre}' (borrado={Borrado})",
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
        fila.IsDeleted = mensaje.IsDeleted;
        fila.CreatedAt = mensaje.CreatedAt;
        fila.UpdatedAt = mensaje.UpdatedAt;

        await dbContext.SaveChangesAsync(context.CancellationToken);
        logger.LogDebug("Proyección statistics: categoría {Id} '{Nombre}'",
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
        fila.IsDeleted = mensaje.IsDeleted;
        fila.CreatedAt = mensaje.CreatedAt;
        fila.UpdatedAt = mensaje.UpdatedAt;

        await dbContext.SaveChangesAsync(context.CancellationToken);
        logger.LogDebug("Proyección statistics: proveedor {Codigo}", mensaje.Codigo);
    }
}
