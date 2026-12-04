using BuildingBlocks.Messaging.Contracts;
using FluentAssertions;
using MassTransit;
using Microsoft.Extensions.Configuration;
using Moq;
using TiendaApi.Api.Dtos.Pedidos;
using TiendaApi.Api.MediatR.Pedidos.Notifications;
using TiendaApi.Api.Services.Email;

namespace TiendaApi.Tests.Unit.MediatR.Pedidos;

public class PedidoCreadoNotificationHandlerTests {
    [Test]
    public async Task PedidoCreadoEmailHandler_EnviaEmailAlAdmin() {
        var publishEndpoint = new Mock<IPublishEndpoint>();
        var configuration = new Mock<IConfiguration>();
        configuration.Setup(c => c["Smtp:AdminEmail"]).Returns("admin@tienda.com");

        var direccion = new DireccionDto {
            Calle = "Gran Vía",
            Ciudad = "Madrid",
            Pais = "España"
        };
        var destinatario = new DestinatarioDto {
            NombreCompleto = "Juan Pérez",
            Email = "juan@test.com",
            Telefono = "+34612345678",
            Direccion = direccion
        };
        var items = new List<PedidoItemDto> {
            new(1, "Laptop", 1, 1000m, 1000m)
        };
        var pedido = new PedidoDto("PED-2024-0001", 1, destinatario, items, 1000m, "Pendiente", null, DateTime.UtcNow);

        var notification = new PedidoCreadoNotification(pedido);
        var handler = new PedidoCreadoEmailHandler(publishEndpoint.Object, configuration.Object);

        await handler.Handle(notification, CancellationToken.None);

        publishEndpoint.Verify(e => e.Publish(It.Is<EnviarEmail>(m =>
            m.To == "admin@tienda.com" &&
            m.Subject.Contains("PED-2024-0001"))), Times.Once);
    }

    [Test]
    public async Task PedidoCreadoEmailHandler_NoEnviaSiNoHayAdminEmail() {
        var publishEndpoint = new Mock<IPublishEndpoint>();
        var configuration = new Mock<IConfiguration>();
        configuration.Setup(c => c["Smtp:AdminEmail"]).Returns((string?)null);

        var direccion = new DireccionDto { Calle = "Calle 1", Ciudad = "Madrid", Pais = "España" };
        var destinatario = new DestinatarioDto
            { NombreCompleto = "Juan", Email = "juan@test.com", Direccion = direccion };
        var items = new List<PedidoItemDto> { new(1, "Producto", 1, 10m, 10m) };
        var pedido = new PedidoDto("PED-2024-0001", 1, destinatario, items, 10m, "Pendiente", null, DateTime.UtcNow);

        var notification = new PedidoCreadoNotification(pedido);
        var handler = new PedidoCreadoEmailHandler(publishEndpoint.Object, configuration.Object);

        await handler.Handle(notification, CancellationToken.None);

        publishEndpoint.Verify(e => e.Publish(It.IsAny<EnviarEmail>()), Times.Never);
    }

    [Test]
    public void PedidoCreadoNotification_ContieneDatosCorrectos() {
        var direccion = new DireccionDto { Calle = "Calle 1", Ciudad = "Madrid", Pais = "España" };
        var destinatario = new DestinatarioDto
            { NombreCompleto = "Juan", Email = "juan@test.com", Direccion = direccion };
        var items = new List<PedidoItemDto> { new(1, "Producto", 1, 10m, 10m) };
        var pedido = new PedidoDto("PED-2024-0001", 1, destinatario, items, 10m, "Pendiente", null, DateTime.UtcNow);

        var notification = new PedidoCreadoNotification(pedido);

        notification.Pedido.Id.Should().Be("PED-2024-0001");
        notification.Pedido.UserId.Should().Be(1);
        notification.Pedido.Total.Should().Be(10m);
    }

    [Test]
    public async Task PedidoCreadoClienteEmailHandler_EnviaConfirmacionAlCliente() {
        // 🎓 Antes solo se avisaba al admin (PedidoCreadoEmailHandler) y el
        // cliente que hizo el pedido no recibía ningún email.
        var publishEndpoint = new Mock<IPublishEndpoint>();

        var destinatario = new DestinatarioDto {
            NombreCompleto = "María García",
            Email = "maria@test.com",
            Direccion = new DireccionDto { Calle = "Gran Vía", Ciudad = "Madrid", Pais = "España" }
        };
        var items = new List<PedidoItemDto> { new(1, "Laptop", 1, 1000m, 1000m) };
        var pedido = new PedidoDto("PED-2024-0001", 1, destinatario, items, 1000m, "Pendiente", null, DateTime.UtcNow);

        var handler = new PedidoCreadoClienteEmailHandler(publishEndpoint.Object);

        await handler.Handle(new PedidoCreadoNotification(pedido), CancellationToken.None);

        publishEndpoint.Verify(e => e.Publish(It.Is<EnviarEmail>(m =>
            m.To == "maria@test.com" &&
            m.Subject.Contains("PED-2024-0001") &&
            m.Subject.Contains("confirmado"))), Times.Once);
    }

    [Test]
    public async Task PedidoCreadoClienteEmailHandler_NoEnviaSiElDestinatarioNoTieneEmail() {
        var publishEndpoint = new Mock<IPublishEndpoint>();

        var destinatario = new DestinatarioDto {
            NombreCompleto = "María García",
            Email = "",
            Direccion = new DireccionDto { Calle = "Gran Vía", Ciudad = "Madrid", Pais = "España" }
        };
        var items = new List<PedidoItemDto> { new(1, "Laptop", 1, 1000m, 1000m) };
        var pedido = new PedidoDto("PED-2024-0001", 1, destinatario, items, 1000m, "Pendiente", null, DateTime.UtcNow);

        var handler = new PedidoCreadoClienteEmailHandler(publishEndpoint.Object);

        await handler.Handle(new PedidoCreadoNotification(pedido), CancellationToken.None);

        publishEndpoint.Verify(e => e.Publish(It.IsAny<EnviarEmail>()), Times.Never);
    }
}
