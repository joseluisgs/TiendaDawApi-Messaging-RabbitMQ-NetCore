using BuildingBlocks.Messaging.Contracts;
using FluentAssertions;
using MassTransit;
using Microsoft.Extensions.Configuration;
using Moq;
using Microsoft.EntityFrameworkCore;
using TiendaApi.Api.Data;
using TiendaApi.Api.Dtos.Productos;
using TiendaApi.Api.MediatR.Productos.Notifications;
using TiendaApi.Api.Services.Email;

namespace TiendaApi.Tests.Unit.MediatR.Productos;

/// <summary>
///     Tests del handler que avisa al admin de un producto nuevo.
///     🎓 En el monolito encolaba el email en el mismo proceso; aquí lo publica en
///     el BUS (RabbitMQ) y es <b>mejor esfuerzo</b>: si el broker no está,
///     la creación del producto no puede fallar.
/// </summary>
public class ProductoCreadoEmailHandlerTests {
    // Se recrean en [SetUp]: cada test parte de mocks limpios, sin arrastrar
    // invocaciones de los tests anteriores (NUnit reutiliza la instancia).
    private Mock<IPublishEndpoint> _publish = null!;
    private ProductoCreadoEmailHandler _handler = null!;

    [SetUp]
    public void SetUp() {
        _publish = new Mock<IPublishEndpoint>();
        _handler = new ProductoCreadoEmailHandler(_publish.Object, ContextoOutbox(), Configuracion("admin@tienda.com"));
    }

    // El handler persiste la fila del outbox tras publicar (P5): en unit test
    // basta con un SaveChanges mockeado, sin proveedor de BD real.
    private static CatalogDbContext ContextoOutbox() {
        var opciones = new DbContextOptionsBuilder<CatalogDbContext>().Options;
        var contexto = new Mock<CatalogDbContext>(opciones);
        contexto.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        return contexto.Object;
    }

    private static IConfiguration Configuracion(string? admin) {
        return new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> {
                ["Smtp:AdminEmail"] = admin
            })
            .Build();
    }

    private static ProductoCreadoNotification Notificacion() {
        return new ProductoCreadoNotification(new ProductoDto(1, "Laptop", "desc", 1299.99m, 10, null,
            new CategoriaResumenDto(1, "Electrónica"), null, DateTime.UtcNow, DateTime.UtcNow));
    }

    [Test]
    public async Task Handle_ConAdminConfigurado_EncolaElAviso() {
        await _handler.Handle(Notificacion(), CancellationToken.None);

        _publish.Verify(e => e.Publish(It.Is<EnviarEmail>(m =>
            m.To == "admin@tienda.com" &&
            m.IsHtml &&
            m.Body.Contains("Laptop"))), Times.Once);
    }

    [Test]
    public async Task Handle_SinAdminConfigurado_NoEnviaNada() {
        var sinAdmin = new ProductoCreadoEmailHandler(_publish.Object, ContextoOutbox(), Configuracion(null));

        await sinAdmin.Handle(Notificacion(), CancellationToken.None);

        _publish.Verify(e => e.Publish(It.IsAny<EnviarEmail>()), Times.Never);
    }

    [Test]
    public async Task Handle_ServicioEmailCaido_NoPropagaLaExcepcion() {
        _publish.Setup(e => e.Publish(It.IsAny<EnviarEmail>()))
            .ThrowsAsync(new InvalidOperationException("broker caído"));

        Func<Task> act = async () => await _handler.Handle(Notificacion(), CancellationToken.None);

        await act.Should().NotThrowAsync("el aviso es mejor esfuerzo: no rompe la creación del producto");
    }
}
