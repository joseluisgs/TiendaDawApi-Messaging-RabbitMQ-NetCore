using CSharpFunctionalExtensions;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using MongoDB.Bson;
using Moq;
using TiendaApi.Api.Dtos.Estadisticas;
using TiendaApi.Api.Errors;
using TiendaApi.Api.Models;
using TiendaApi.Api.Projections;
using TiendaApi.Api.Services.Estadisticas;
using TiendaApi.Api.Services.Historial;

namespace TiendaApi.Tests.Unit.Services.Estadisticas;

/// <summary>
///     Tests del servicio de estadísticas con los datos mockeados.
///     🎓 En el monolito el servicio leía repositorios con los modelos de
///     dominio ya construidos; en la variante Refit llegaban <i>snapshots</i>
///     por JSON y había que convertirlos. Desde la Fase B (B3-B4) TODA la
///     lectura (catálogo, pedidos y usuarios) viene del repositorio de la
///     proyección local mockeado aquí — solo el histórico sigue con su client
///     Refit. Los errores de mapeo eran SILENCIOSOS (el cálculo devolvía ceros
///     en vez de fallar), así que se cubren explícitamente.
/// </summary>
public class EstadisticasServiceTests {
    // Se recrean en [SetUp]: cada test parte de mocks limpios (NUnit reutiliza
    // la instancia del fixture).
    private Mock<IProyeccionRepository> _proyeccion = null!;
    private EstadisticasService _service = null!;

    [SetUp]
    public void SetUp() {
        _proyeccion = new Mock<IProyeccionRepository>();

        _service = new EstadisticasService(
            _proyeccion.Object, NullLogger<EstadisticasService>.Instance);

        // Todo desde la proyección local: las cuatro listas visibles + pedidos.
        _proyeccion.Setup(p => p.GetCatalogosAsync())
            .ReturnsAsync(new CatalogoProyecciones(Productos(), Categorias(), Proveedores(), Usuarios()));
        _proyeccion.Setup(p => p.GetPedidosAsync())
            .ReturnsAsync(Pedidos());
        _proyeccion.Setup(p => p.CountProductosBorradosAsync())
            .ReturnsAsync(0);
        _proyeccion.Setup(p => p.ExisteProductoAsync(It.IsAny<long>()))
            .ReturnsAsync(true);
        _proyeccion.Setup(p => p.GetPreciosAsync(It.IsAny<long>(), It.IsAny<DateTime?>(),
                It.IsAny<DateTime?>(), It.IsAny<int>()))
            .ReturnsAsync([new PuntoSerie(DateTime.UtcNow.AddDays(-1), 1299.99m)]);
    }

    private static List<Producto> Productos() {
        return [
            new Producto {
                Id = 1, Nombre = "Laptop Dell XPS 15", Precio = 1299.99m, Stock = 10,
                CategoriaId = 1, ProveedorId = "Distribuc01", CreatedAt = DateTime.UtcNow
            },
            new Producto {
                Id = 2, Nombre = "Camiseta Nike", Precio = 29.99m, Stock = 50,
                CategoriaId = 2, ProveedorId = "Distribuc01", CreatedAt = DateTime.UtcNow
            },
            new Producto {
                Id = 3, Nombre = "Clean Code", Precio = 42.99m, Stock = 25,
                CategoriaId = 3, ProveedorId = "Editorial01", CreatedAt = DateTime.UtcNow
            }
        ];
    }

    private static List<Categoria> Categorias() {
        return [
            new Categoria { Id = 1, Nombre = "Electrónica" },
            new Categoria { Id = 2, Nombre = "Ropa" },
            new Categoria { Id = 3, Nombre = "Libros" }
        ];
    }

    private static List<Proveedor> Proveedores() {
        return [
            new Proveedor { Codigo = "Distribuc01", Nombre = "Distribuciones DAW" },
            new Proveedor { Codigo = "Editorial01", Nombre = "Editorial Código Limpio" }
        ];
    }

    private static List<UsuarioProyectado> Usuarios() {
        return [
            new UsuarioProyectado(1, "admin", DateTime.UtcNow.AddDays(-30)),
            new UsuarioProyectado(2, "userdaw", DateTime.UtcNow.AddDays(-10))
        ];
    }

    private static List<Pedido> Pedidos() {
        return [PedidoCon("6af0b4ed01265a8f9a0bebe8",
            new PedidoItem {
                ProductoId = 1, NombreProducto = "Laptop Dell XPS 15",
                Cantidad = 2, Precio = 1299.99m, Subtotal = 2599.98m
            }, 2599.98m)];
    }

    /// <summary>Pedido de dominio con un solo artículo (los tests lo rellenan).</summary>
    private static Pedido PedidoCon(string id, PedidoItem item, decimal total) {
        return new Pedido {
            Id = ObjectId.Parse(id),
            UserId = 2,
            Items = [item],
            Total = total,
            Estado = "PENDIENTE",
            IsDeleted = false,
            CreatedAt = DateTime.UtcNow.AddDays(-1),
            UpdatedAt = DateTime.UtcNow.AddDays(-1)
        };
    }

    // ────────────────────────────────────────────────────────────────

    [Test]
    public async Task Inventario_CruzaProductoConCategoria_YProveedor() {
        Result<InventarioDto, DomainError> result = await _service.InventarioAsync(5);

        result.IsSuccess.Should().BeTrue();
        // Si CategoriaId llegara a 0 (mapeo roto), porCategoria saldría vacío.
        result.Value.PorCategoria.Should().HaveCount(3,
            "cada producto debe colgar de su categoría (la referencia viene ANIDADA en el JSON)");
    }

    [Test]
    public async Task Inventario_AgotaLosQueTienenStockCero() {
        Result<InventarioDto, DomainError> result = await _service.InventarioAsync(5);

        result.IsSuccess.Should().BeTrue();
        result.Value.Productos.Total.Should().Be(3);
        result.Value.Productos.StockTotal.Should().Be(85, "10 + 50 + 25");
    }

    [Test]
    public async Task Resumen_CuentaPedidos_YRecaudacion() {
        _proyeccion.Setup(p => p.GetPedidosAsync()).ReturnsAsync(Pedidos());

        Result<ResumenEstadisticasDto, DomainError> result = await _service.ResumenAsync(null, null);

        result.IsSuccess.Should().BeTrue();
        result.Value.Ventas.Pedidos.Should().Be(1);
        result.Value.Ventas.Recaudacion.Should().Be(2599.98m);
        result.Value.Usuarios.Total.Should().Be(2);
    }

    [Test]
    public async Task Resumen_LasCategoriasSinProducto_SaleConCero() {
        // Con los 3 productos mapeados bien, ninguna categoría queda "sin producto".
        Result<ResumenEstadisticasDto, DomainError> result = await _service.ResumenAsync(null, null);

        result.IsSuccess.Should().BeTrue();
        result.Value.Categorias.SinProductos.Should().Be(0,
            "si CategoriaId llegara a 0, las 3 categorías parecerían vacías");
        result.Value.Categorias.Total.Should().Be(3);
    }

    [Test]
    public async Task Clientes_ProductoFavorito_VieneDelItemDesnormalizado() {
        _proyeccion.Setup(p => p.GetPedidosAsync()).ReturnsAsync(Pedidos());

        Result<ClientesEstadisticasDto, DomainError> result = await _service.ClientesAsync(null, null, 5);

        result.IsSuccess.Should().BeTrue();
        result.Value.Clientes.Should().ContainSingle();
        // Depende de PedidoItem.NombreProducto, que viaja desnormalizado en orders.
        result.Value.Clientes[0].ProductoFavorito.Should().Be("Laptop Dell XPS 15");
        result.Value.Clientes[0].Gasto.Should().Be(2599.98m);
    }

    [Test]
    public async Task Proveedores_AgrupaPorCodigoDelProducto() {
        // Pedidos que cubren los DOS proveedores, para comprobar el cruce.
        _proyeccion.Setup(p => p.GetPedidosAsync()).ReturnsAsync(
        [
            PedidoCon("6af0b4ed01265a8f9a0bebe8",
                new PedidoItem {
                    ProductoId = 1, NombreProducto = "Laptop Dell XPS 15",
                    Cantidad = 1, Precio = 1299.99m, Subtotal = 1299.99m
                }, 1299.99m),
            PedidoCon("6af0b4ed01265a8f9a0bebe9",
                new PedidoItem {
                    ProductoId = 3, NombreProducto = "Clean Code",
                    Cantidad = 2, Precio = 42.99m, Subtotal = 85.98m
                }, 85.98m)
        ]);

        Result<ProveedoresEstadisticasDto, DomainError> result = await _service.ProveedoresAsync(null, null);

        result.IsSuccess.Should().BeTrue();
        result.Value.Proveedores.Should().HaveCount(2,
            "el cruce producto→proveedor usa ProveedorId, que viene anidado en el JSON");
        result.Value.Proveedores.Select(p => p.Codigo).Should().BeEquivalentTo("Distribuc01", "Editorial01");
    }

    [Test]
    public async Task Ventas_AgrupacionInvalida_Devuelve400() {
        Result<VentasSerieDto, DomainError> result = await _service.VentasAsync(null, null, "trimestre");

        result.IsFailure.Should().BeTrue();
        result.Error.Message.Should().Contain("trimestre");
    }

    [Test]
    public async Task Precios_ProductoInexistente_Devuelve404() {
        // La proyección es el espejo del dueño: si el producto no está (o está
        // borrado lógicamente), no aparece → 404, igual que antes lo decía el
        // listado público de catalog y FindByIdAsync en el monolito.
        _proyeccion.Setup(p => p.ExisteProductoAsync(999999)).ReturnsAsync(false);

        Result<PreciosEstadisticasDto, DomainError> result = await _service.PreciosAsync(999999, null, null);

        result.IsFailure.Should().BeTrue();
        result.Error.Should().BeOfType<NotFoundError>(
            "el 404 lo decide el espejo del dueño, igual que FindByIdAsync en el monolito");
    }

    [Test]
    public async Task Precios_SerieDesdeLaProyeccion_DevuelveEstadisticas() {
        // Fase B (slice del histórico): la serie ya NO viene de historical por
        // Refit — sale de la copia local con los MISMOS criterios (rango + techo
        // de 200 puntos) y la calculadora ordena igual que siempre.
        Result<PreciosEstadisticasDto, DomainError> result = await _service.PreciosAsync(1, null, null);

        result.IsSuccess.Should().BeTrue();
        result.Value.Puntos.Should().Be(1, "la serie viene de la copia local (mockeada)");
        result.Value.Maximo.Should().Be(1299.99m);
        result.Value.Serie.Should().HaveCount(1);
        _proyeccion.Verify(p => p.GetPreciosAsync(1, null, null, 200), Times.Once,
            "la vista usa el MISMO techo de 200 puntos que usaba por Refit");
    }

    [Test]
    public async Task Resumen_ProductosBorrados_SumanEnElTotalSinEntrarEnLosActivos() {
        // Antes el contador de borrados venía del TotalCount del listado
        // filtrado de catalog; ahora conviven en la copia marcados con IsDeleted.
        _proyeccion.Setup(p => p.CountProductosBorradosAsync()).ReturnsAsync(4);

        Result<ResumenEstadisticasDto, DomainError> result = await _service.ResumenAsync(null, null);

        result.IsSuccess.Should().BeTrue();
        result.Value.Productos.Total.Should().Be(7, "3 activos de la proyección + 4 borrados");
        result.Value.Productos.Activos.Should().Be(3);
        result.Value.Productos.Borrados.Should().Be(4);
    }
}
