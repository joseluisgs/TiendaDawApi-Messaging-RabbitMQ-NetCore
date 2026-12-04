using FluentAssertions;
using Moq;
using TiendaApi.Api.Dtos.Productos;
using TiendaApi.Api.MediatR.Productos.Notifications;
using BuildingBlocks.Messaging.Contracts;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using TiendaApi.Api.Data;

namespace TiendaApi.Tests.Unit.MediatR.Productos;

/// <summary>
///     Tests de <see cref="PrecioHistoricoHandler" />: la semántica del dual-write de
///     precios que el monolito hacía contra Cassandra y que ahora se PUBLICA
///     en el bus (RabbitMQ) y consume el microservicio historical.
///     Reglas del monolito a preservar:
///     - Alta → punto de NACIMIENTO siempre.
///     - Actualización → punto SOLO si el precio cambió de verdad.
///     - Si el servicio remoto falla → no se propaga (modo degradado).
/// </summary>
public class PrecioHistoricoHandlerTests {
    private PrecioHistoricoHandler _handler = null!;

    // Se recrean en [SetUp]: cada test parte de mocks limpios, sin arrastrar
    // invocaciones de los tests anteriores (NUnit reutiliza la instancia).
    private Mock<IPublishEndpoint> _publish = null!;

    // El handler persiste la fila del outbox tras publicar (P5): en unit test
    // basta con un SaveChanges mockeado, sin proveedor de BD real.
    private static CatalogDbContext ContextoOutbox() {
        var opciones = new DbContextOptionsBuilder<CatalogDbContext>().Options;
        var contexto = new Mock<CatalogDbContext>(opciones);
        contexto.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        return contexto.Object;
    }

    [SetUp]
    public void SetUp() {
        _publish = new Mock<IPublishEndpoint>();
        _handler = new PrecioHistoricoHandler(_publish.Object, ContextoOutbox());
    }

    private static ProductoDto Producto(decimal precio) {
        return new ProductoDto(
            7, "Laptop", "desc", precio, 10, null,
            new CategoriaResumenDto(1, "Electrónica"),
            null, DateTime.UtcNow, DateTime.UtcNow);
    }

    [Test]
    public async Task Handle_ProductoCreado_RegistraElPrecioDeNacimiento() {
        await _handler.Handle(new ProductoCreadoNotification(Producto(1299.99m)), CancellationToken.None);

        _publish.Verify(p => p.Publish(It.Is<RegistrarPrecioHistorico>(m => m.ProductoId == 7 && m.Precio == 1299.99m)), Times.Once);
    }

    [Test]
    public async Task Handle_Actualizado_PrecioCambiado_RegistraElNuevoPrecio() {
        await _handler.Handle(new ProductoActualizadoNotification(
            Producto(999.99m), 1299.99m), CancellationToken.None);

        _publish.Verify(p => p.Publish(It.Is<RegistrarPrecioHistorico>(m => m.ProductoId == 7 && m.Precio == 999.99m)), Times.Once);
    }

    [Test]
    public async Task Handle_Actualizado_PrecioIgual_NoRegistraNada() {
        // Solo cambió el stock: el historial registra cambios de precio, no ediciones.
        await _handler.Handle(new ProductoActualizadoNotification(
            Producto(1299.99m), 1299.99m), CancellationToken.None);

        _publish.Verify(p => p.Publish(It.IsAny<RegistrarPrecioHistorico>()), Times.Never);
    }

    [Test]
    public async Task Handle_ServicioNoDisponible_NoPropagaLaExcepcion() {
        _publish.Setup(p => p.Publish(It.IsAny<RegistrarPrecioHistorico>()))
            .ThrowsAsync(new InvalidOperationException("historical caído"));

        Func<Task> act = async () => await _handler.Handle(
            new ProductoCreadoNotification(Producto(10m)), CancellationToken.None);

        await act.Should().NotThrowAsync("el dual-write es degradado: nunca rompe la escritura del producto");
    }
}
