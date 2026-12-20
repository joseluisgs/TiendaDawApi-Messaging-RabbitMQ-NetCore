using BuildingBlocks.Messaging.Contracts;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using TiendaApi.Api.Data;

namespace TiendaApi.Api.Projections;

/// <summary>
///     Consumidor que mantiene las proyecciones de Backup a partir de los
///     eventos de <b>catalog</b> (Fase B · B4).
///     🎓 Es el otro lado del contrato: catalog publica el estado completo
///     (event-carried state transfer) y aquí se hace un <c>upsert</c> por clave.
///     🎓 <b>Cola propia</b>: el exchange del mensaje es un fanout, así que
///     graphql, statistics y backup reciben cada evento POR SEPARADO (una cola
///     por servicio: <c>catalogo-proyeccion</c>, <c>estadisticas-proyeccion</c> y
///     <c>backup-proyeccion</c>). Si compartieran cola competirían entre ellos y
///     cada proyección recibiría a medias los eventos.
///     🎓 A diferencia de statistics (que solo copia los campos que calcula),
///     aquí se copian TODOS los campos que exporta el backup —descripción,
///     imagen, contacto, fechas y <c>IsDeleted</c>—: el espejo de cada servicio
///     refleja LO QUE LEE.
///     🎓 Alta, modificación y borrado lógico son el MISMO camino: se asignan
///     los campos del mensaje y se guarda. No se borra nunca la fila, porque el
///     export con <c>incluirBorrados</c> la necesita (mismo criterio que el
///     dueño, que tampoco borra físicamente).
///     🎓 At-least-once: si el broker entrega dos veces, el upsert es
///     idempotente (mismo estado final) — ver doc/39 §39.11.
/// </summary>
public class BackupProyeccionConsumer(
    ProyeccionDbContext dbContext,
    ILogger<BackupProyeccionConsumer> logger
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

        // Copia COMPLETA: el backup exporta descripción, imagen y fechas.
        fila.Nombre = mensaje.Nombre;
        fila.Descripcion = mensaje.Descripcion;
        fila.Precio = mensaje.Precio;
        fila.Stock = mensaje.Stock;
        fila.Imagen = mensaje.Imagen;
        fila.CategoriaId = mensaje.CategoriaId;
        fila.ProveedorCodigo = mensaje.ProveedorCodigo;
        fila.IsDeleted = mensaje.IsDeleted;
        fila.CreatedAt = mensaje.CreatedAt;
        fila.UpdatedAt = mensaje.UpdatedAt;

        await dbContext.SaveChangesAsync(context.CancellationToken);
        logger.LogDebug("Proyección backup: producto {Id} '{Nombre}' (borrado={Borrado})",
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
        logger.LogDebug("Proyección backup: categoría {Id} '{Nombre}'",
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
        logger.LogDebug("Proyección backup: proveedor {Codigo}", mensaje.Codigo);
    }
}
