using BuildingBlocks.Messaging.Contracts;
using TiendaApi.Api.Models;

namespace TiendaApi.Api.Projections;

/// <summary>
///     Fábrica del contrato de proyección de pedidos (Fase B · B2).
///     🎓 Mismo papel que <c>CatalogoProyeccion</c> en catalog: UN solo punto de
///     construcción para que los 6 commands y el seeder publiquen exactamente lo
///     mismo (1 línea por sitio).
///     🎓 El <c>ObjectId</c> de Mongo viaja como string: no se traduce, la
///     proyección es un espejo.
///     🎓 El borrado lógico ya viene marcado en la entidad (los commands hacen
///     <c>IsDeleted = true</c>), por eso el parámetro solo lo fuerza en la
///     semilla o en casos donde la instancia local no lo tenga.
/// </summary>
public static class OrdersProyeccion {
    /// <summary>Construye el estado completo del pedido a partir de la entidad.</summary>
    /// <param name="pedido">Entidad ya cargada (con sus items).</param>
    /// <param name="isDeleted">Fuerza el borrado lógico si la entidad no lo trae.</param>
    /// <returns>Contrato listo para publicar.</returns>
    public static ProyectarPedido De(Pedido pedido, bool isDeleted = false) =>
        new(
            pedido.Id.ToString(),
            pedido.UserId,
            pedido.Destinatario is null
                ? null
                : new ProyectarPedidoDestinatario(
                    pedido.Destinatario.NombreCompleto,
                    pedido.Destinatario.Email,
                    pedido.Destinatario.Telefono,
                    pedido.Destinatario.Direccion is null
                        ? null
                        : new ProyectarPedidoDireccion(
                            pedido.Destinatario.Direccion.Calle,
                            pedido.Destinatario.Direccion.Numero,
                            pedido.Destinatario.Direccion.Ciudad,
                            pedido.Destinatario.Direccion.Provincia,
                            pedido.Destinatario.Direccion.Pais,
                            pedido.Destinatario.Direccion.CodigoPostal)),
            pedido.Items
                .Select(i => new ProyectarPedidoItem(
                    i.ProductoId, i.NombreProducto, i.Cantidad, i.Precio, i.Subtotal))
                .ToList(),
            pedido.Total,
            pedido.Estado,
            pedido.DireccionEnvio,
            isDeleted || pedido.IsDeleted,
            pedido.CreatedAt,
            pedido.UpdatedAt);
}
