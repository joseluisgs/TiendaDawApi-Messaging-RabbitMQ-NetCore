using BuildingBlocks.Messaging.Contracts;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using TiendaApi.Api.Data;

namespace TiendaApi.Api.Projections;

/// <summary>
///     Consumidor que mantiene la proyección de PEDIDOS de GraphQL a partir de
///     los eventos de <b>orders</b> (Fase B · B2).
///     🎓 Mismo contrato que el de catalog: el mensaje trae el estado completo y
///     aquí solo se hace <c>upsert</c> por id. Los artículos llegan en el
///     mensaje, así que se reemplazan enteros (borra los viejos, inserta los
///     nuevos): una proyección no tiene historial propio.
///     🎓 At-least-once: el <c>upsert</c> es idempotente, un duplicado deja el
///     mismo estado final (doc/39 §39.11).
/// </summary>
public class PedidosProyeccionConsumer(
    ProyeccionDbContext dbContext,
    ILogger<PedidosProyeccionConsumer> logger
) : IConsumer<ProyectarPedido> {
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
            // Los artículos son un espejo del mensaje: se reemplazan enteros.
            dbContext.PedidoItems.RemoveRange(fila.Items);
            fila.Items = [];
        }

        fila.UserId = mensaje.UserId;
        fila.DestinatarioNombre = mensaje.Destinatario?.NombreCompleto;
        fila.DestinatarioEmail = mensaje.Destinatario?.Email;
        fila.DestinatarioTelefono = mensaje.Destinatario?.Telefono;
        fila.DireccionCalle = mensaje.Destinatario?.Direccion?.Calle;
        fila.DireccionNumero = mensaje.Destinatario?.Direccion?.Numero;
        fila.DireccionCiudad = mensaje.Destinatario?.Direccion?.Ciudad;
        fila.DireccionProvincia = mensaje.Destinatario?.Direccion?.Provincia;
        fila.DireccionPais = mensaje.Destinatario?.Direccion?.Pais;
        fila.DireccionCodigoPostal = mensaje.Destinatario?.Direccion?.CodigoPostal;
        fila.Total = mensaje.Total;
        fila.Estado = mensaje.Estado;
        fila.DireccionEnvio = mensaje.DireccionEnvio;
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
        logger.LogDebug("Proyección GraphQL: pedido {Id} ({Estado}, {Total}) de {Usuario}",
            mensaje.Id, mensaje.Estado, mensaje.Total, mensaje.UserId);
    }
}
