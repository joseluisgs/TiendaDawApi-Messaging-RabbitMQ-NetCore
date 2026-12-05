using CSharpFunctionalExtensions;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using TiendaApi.Api.Dtos.Common;
using TiendaApi.Api.Dtos.Estadisticas;
using TiendaApi.Api.Errors;
using TiendaApi.Api.Models;
using TiendaApi.Api.Projections;
using TiendaApi.Api.Services.Estadisticas;
using TiendaApi.Api.Services.Historial;
using TiendaApi.Api.Services.Identity;
using TiendaApi.Api.Services.Orders;

namespace TiendaApi.Tests.Unit.Services.Estadisticas;

/// <summary>
///     Tests del servicio de estadísticas con los datos mockeados.
///     🎓 en el monolito el servicio leía repositorios con
///     los modelos de dominio ya construidos; en la variante Refit llegaban
///     <i>snapshots</i> por JSON y había que convertirlos. Desde la Fase B (B3)
///     el CATÁLOGO vuelve a venir como modelos de dominio, pero desde el
///     repositorio de la proyección local (mockeado aquí); pedidos y usuarios
///     siguen llegando como snapshots por Refit. Los errores de mapeo son
///     SILENCIOSOS (el cálculo devuelve ceros en vez de fallar), así que se
///     cubren explícitamente.
/// </summary>
public class EstadisticasServiceTests {
    private Mock<IHistorialApi> _historial = null!;

    // Se recrean en [SetUp]: cada test parte de mocks limpios (NUnit reutiliza
    // la instancia del fixture).
    private Mock<IOrdersApi> _orders = null!;
    private Mock<IProyeccionRepository> _proyeccion = null!;
    private EstadisticasService _service = null!;
    private Mock<IUsersApi> _users = null!;

    [SetUp]
    public void SetUp() {
        _orders = new Mock<IOrdersApi>();
        _users = new Mock<IUsersApi>();
        _historial = new Mock<IHistorialApi>();
        _proyeccion = new Mock<IProyeccionRepository>();

        _service = new EstadisticasService(
            _orders.Object, _users.Object, _historial.Object, _proyeccion.Object,
            NullLogger<EstadisticasService>.Instance);

        // Catálogos por defecto desde la proyección: las tres listas activas.
        _proyeccion.Setup(p => p.GetCatalogosAsync())
            .ReturnsAsync(new CatalogoProyecciones(Productos(), Categorias(), Proveedores()));
        _proyeccion.Setup(p => p.CountProductosBorradosAsync())
            .ReturnsAsync(0);
        _proyeccion.Setup(p => p.ExisteProductoAsync(It.IsAny<long>()))
            .ReturnsAsync(true);

        // Usuarios por Refit: página 0 con TODO y página 1 vacía — así el
        // bucle de paginación corta bien y además se comprueba.
        List<UsuarioSnapshot> usuarios = Usuarios();
        _users.Setup(u => u.GetUsuariosAsync(It.IsAny<int>(), It.IsAny<int>()))
            .ReturnsAsync((int p, int s) => Pagina(usuarios, p));
        _orders.Setup(o => o.GetPedidosAsync()).ReturnsAsync(Pedidos());
    }

    /// <summary>Página con todo en la 0 y vacía en las demás (corta el bucle).</summary>
    private static PagedResult<T> Pagina<T>(List<T> items, int page) {
        return new PagedResult<T> {
            Items = page == 0 ? items : Enumerable.Empty<T>(),
            TotalCount = items.Count,
            Page = page + 1,
            PageSize = 100
        };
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

    private static List<UsuarioSnapshot> Usuarios() {
        return [
            new UsuarioSnapshot(1, "admin", DateTime.UtcNow.AddDays(-30)),
            new UsuarioSnapshot(2, "userdaw", DateTime.UtcNow.AddDays(-10))
        ];
    }

    private static List<PedidoSnapshot> Pedidos() {
        return [
            new PedidoSnapshot("6af0b4ed01265a8f9a0bebe8", 2,
                [new PedidoItemSnapshot(1, "Laptop Dell XPS 15", 2, 1299.99m)],
                2599.98m, "PENDIENTE", false, DateTime.UtcNow.AddDays(-1))
        ];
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
        _orders.Setup(o => o.GetPedidosAsync()).ReturnsAsync(Pedidos());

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
        _orders.Setup(o => o.GetPedidosAsync()).ReturnsAsync(Pedidos());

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
        _orders.Setup(o => o.GetPedidosAsync()).ReturnsAsync(
        [
            new PedidoSnapshot("6af0b4ed01265a8f9a0bebe8", 2,
                [new PedidoItemSnapshot(1, "Laptop Dell XPS 15", 1, 1299.99m)],
                1299.99m, "PENDIENTE", false, DateTime.UtcNow.AddDays(-1)),
            new PedidoSnapshot("6af0b4ed01265a8f9a0bebe9", 2,
                [new PedidoItemSnapshot(3, "Clean Code", 2, 42.99m)],
                85.98m, "PENDIENTE", false, DateTime.UtcNow.AddDays(-1))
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
