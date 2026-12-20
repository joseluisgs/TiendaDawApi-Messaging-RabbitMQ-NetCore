using BuildingBlocks.Messaging.Contracts;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using TiendaApi.Api.Data;

namespace TiendaApi.Api.Projections;

/// <summary>
///     Consumidor que mantiene las proyecciones de Statistics a partir de los
///     eventos de <b>catalog</b>, <b>orders</b> e <b>identity</b> (Fase B · B3-B4).
///     🎓 Es el otro lado del contrato: cada dueño publica el estado completo
///     (event-carried state transfer) y aquí se hace un <c>upsert</c> por clave.
///     🎓 <b>Cola propia</b>: el exchange del mensaje es un fanout, así que
///     graphql, statistics y backup reciben cada evento POR SEPARADO (una cola
///     por servicio). Si compartieran cola competirían entre ellos y cada
///     proyección recibiría a medias los eventos.
///     🎓 <b>Lean</b>: solo se copian los campos que consulta la calculadora —
///     el espejo de cada servicio refleja LO QUE CONSULTA.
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
    , IConsumer<ProyectarProveedor>
    , IConsumer<ProyectarPedido>
    , IConsumer<ProyectarUsuario> {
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

    /// <inheritdoc />
    public async Task Consume(ConsumeContext<ProyectarPedido> context) {
        ProyectarPedido mensaje = context.Message;

        PedidoProyeccion? fila = await dbContext.Pedidos
            .Include(p => p.Items)
            .FirstOrDefaultAsync(p => p.Id == mensaje.Id, context.CancellationToken);

        if (fila is null) {
            fila = new PedidoProyeccion { Id = mensaje.Id };
            dbContext.Pedidos.Add(fila);
        } else if (fila.Items.Count > 0) {
            // Los artículos son un espejo del mensaje: se reemplazan enteros
            // (mismo criterio que la proyección de pedidos de graphql, B2).
            dbContext.PedidoItems.RemoveRange(fila.Items);
            fila.Items = [];
        }

        fila.UserId = mensaje.UserId;
        fila.Total = mensaje.Total;
        fila.Estado = mensaje.Estado;
        fila.IsDeleted = mensaje.IsDeleted;
        fila.CreatedAt = mensaje.CreatedAt;
        fila.UpdatedAt = mensaje.UpdatedAt;

        foreach (ProyectarPedidoItem item in mensaje.Items) {
            fila.Items.Add(new PedidoItemProyeccion {
                PedidoId = mensaje.Id,
                ProductoId = item.ProductoId,
                NombreProducto = item.NombreProducto,
                Cantidad = item.Cantidad,
                Precio = item.Precio,
                Subtotal = item.Subtotal
            });
        }

        await dbContext.SaveChangesAsync(context.CancellationToken);
        logger.LogDebug("Proyección statistics: pedido {Id} ({Estado}, {Total}) de {Usuario}",
            mensaje.Id, mensaje.Estado, mensaje.Total, mensaje.UserId);
    }

    /// <inheritdoc />
    public async Task Consume(ConsumeContext<ProyectarUsuario> context) {
        ProyectarUsuario mensaje = context.Message;

        UsuarioProyeccion? fila = await dbContext.Usuarios
            .FirstOrDefaultAsync(u => u.Id == mensaje.Id, context.CancellationToken);

        if (fila is null) {
            fila = new UsuarioProyeccion { Id = mensaje.Id };
            dbContext.Usuarios.Add(fila);
        }

        fila.UserName = mensaje.UserName;
        fila.Email = mensaje.Email;
        fila.IsDeleted = mensaje.IsDeleted;
        fila.CreatedAt = mensaje.CreatedAt;
        fila.UpdatedAt = mensaje.UpdatedAt;

        await dbContext.SaveChangesAsync(context.CancellationToken);
        logger.LogDebug("Proyección statistics: usuario {Id} '{UserName}' (borrado={Borrado})",
            mensaje.Id, mensaje.UserName, mensaje.IsDeleted);
    }
}
