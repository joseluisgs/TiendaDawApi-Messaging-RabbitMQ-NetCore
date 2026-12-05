using System.Security.Claims;
using FluentAssertions;
using Moq;
using TiendaApi.Api.Dtos.Categorias;
using TiendaApi.Api.Dtos.Common;
using TiendaApi.Api.Dtos.Pedidos;
using TiendaApi.Api.Dtos.Productos;
using TiendaApi.Api.GraphQL.Queries;
using TiendaApi.Api.Projections;
using TiendaApi.Api.Services.Orders;

namespace TiendaApi.Tests.Unit.GraphQL;

/// <summary>
///     Tests de las queries GraphQL con los clients Refit mockeados.
///     ðŸŽ“ En el monolito las queries pasaban por MediatR;
///     aquÃ­ son la llamada REST equivalente. Se cubre tambiÃ©n el mapeo de errores
///     (404 â†’ null) y el hecho de que <c>misPedidos</c> delega el filtro en orders.
/// </summary>
public class TiendaQueryTests {
    // Se recrean en [SetUp]: cada test parte de mocks limpios (NUnit reutiliza
    // la instancia del fixture).
    private Mock<IProyeccionRepository> _proyeccion = null!;
    private TiendaQuery _query = null!;

    [SetUp]
    public void SetUp() {
        _proyeccion = new Mock<IProyeccionRepository>();
        _query = new TiendaQuery();

        _proyeccion.Setup(r => r.GetProductosAsync(It.IsAny<int>(), It.IsAny<int>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Pagina(new List<ProductoDto> {
                new(1, "Laptop", "desc", 1299.99m, 10, null,
                    new CategoriaResumenDto(1, "Electrónica"),
                    new ProveedorResumenDto("Distribuc01", "Dist"),
                    DateTime.UtcNow, DateTime.UtcNow)
            }));
        _proyeccion.Setup(r => r.GetCategoriasAsync(It.IsAny<int>(), It.IsAny<int>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Pagina(new List<CategoriaDto> {
                new(1, "Electrónica", "dispositivos", DateTime.UtcNow, DateTime.UtcNow)
            }));
    }

    private static PagedResult<T> Pagina<T>(List<T> items) {
        return new PagedResult<T> {
            Items = items,
            TotalCount = items.Count,
            Page = 1,
            PageSize = 100
        };
    }

    // â”€â”€ productos â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€

    [Test]
    public async Task GetProductos_DevuelveLosDeLaPrimeraPagina() {
        IReadOnlyList<ProductoDto> resultado = await _query.GetProductos(_proyeccion.Object);

        resultado.Should().HaveCount(1);
        resultado[0].Nombre.Should().Be("Laptop");
        _proyeccion.Verify(r => r.GetProductosAsync(0, 100, It.IsAny<CancellationToken>()), Times.Once,
            "GraphQL pide la primera página completa, sin filtros");
    }

    [Test]
    public async Task GetProducto_Existente_DevuelveElDto() {
        _proyeccion.Setup(r => r.GetProductoAsync(1, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ProductoDto(1, "Laptop", "d", 10m, 5, null,
                new CategoriaResumenDto(1, "Electrónica"), null,
                DateTime.UtcNow, DateTime.UtcNow));

        ProductoDto? resultado = await _query.GetProducto(1, _proyeccion.Object);

        resultado.Should().NotBeNull();
        resultado!.Id.Should().Be(1);
    }

    [Test]
    public async Task GetProducto_NoEstaEnLaProyeccion_DevuelveNull() {
        // Fase B: ya no hay 404 que mapear — lo que no está en la copia local
        // (inexistente o borrado lógicamente) simplemente no existe para GraphQL.
        _proyeccion.Setup(r => r.GetProductoAsync(999999, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ProductoDto?)null);

        ProductoDto? resultado = await _query.GetProducto(999999, _proyeccion.Object);

        resultado.Should().BeNull();
    }

    [Test]
    public async Task GetProductosPaged_ConvierteABase1() {
        // GraphQL expone base 1; la proyección trabaja con base 0.
        await _query.GetProductosPaged(_proyeccion.Object, 3, 25);

        _proyeccion.Verify(r => r.GetProductosAsync(2, 25, It.IsAny<CancellationToken>()), Times.Once,
            "page=3 en GraphQL = page=2 en la proyección");
    }

    [Test]
    public async Task GetCategoria_Existente_DevuelveElDto() {
        _proyeccion.Setup(r => r.GetCategoriaAsync(1, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CategoriaDto(1, "Electrónica", "d", DateTime.UtcNow, DateTime.UtcNow));

        CategoriaDto? resultado = await _query.GetCategoria(1, _proyeccion.Object);

        resultado!.Nombre.Should().Be("Electrónica");
    }

    // â”€â”€ pedidos â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€

    [Test]
    public async Task GetPedidos_DevuelveLaProyeccionLocal() {
        _proyeccion.Setup(r => r.GetPedidosAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<PedidoDto> {
                new("6af0b4ed01265a8f9a0bebe8", 2, null!, [], 10m, "PENDIENTE", null, DateTime.UtcNow)
            });

        IReadOnlyList<PedidoDto> resultado = await _query.GetPedidos(_proyeccion.Object);

        resultado.Should().ContainSingle();
        _proyeccion.Verify(r => r.GetPedidosAsync(It.IsAny<CancellationToken>()), Times.Once,
            "la query lee la copia local: ya no hay llamada REST a orders (B2)");
    }

    [Test]
    public async Task GetMisPedidos_SinClaim_NoConsulta() {
        var sinClaims = new ClaimsPrincipal(new ClaimsIdentity());

        GraphQLException? lanzada = await CapturarAsync(() => _query.GetMisPedidos(sinClaims, _proyeccion.Object));

        lanzada.Should().NotBeNull("un token sin identidad no debe consultar nada");
        _proyeccion.Verify(r => r.GetMisPedidosAsync(It.IsAny<long>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Test]
    public async Task GetMisPedidos_ConClaim_FiltraEnLaProyeccionLocal() {
        // El filtro por usuario lo aplica orders con el JWT: GraphQL solo propaga.
        var identity = new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, "2") }, "test");
        var user = new ClaimsPrincipal(identity);

        _proyeccion.Setup(r => r.GetMisPedidosAsync(2, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<PedidoDto> {
                new("6af0b4ed01265a8f9a0bebe9", 2, null!, [], 5m, "PENDIENTE", null, DateTime.UtcNow)
            });

        IReadOnlyList<PedidoDto> resultado = await _query.GetMisPedidos(user, _proyeccion.Object);

        resultado.Should().ContainSingle(p => p.UserId == 2);
        _proyeccion.Verify(r => r.GetMisPedidosAsync(2, It.IsAny<CancellationToken>()), Times.Once,
            "el filtro por usuario se aplica sobre la proyección con el userId del claim");
    }

    [Test]
    public async Task GetMisPedidos_ClaimNoNumerico_NoConsulta() {
        var identity = new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, "abc") }, "test");
        var user = new ClaimsPrincipal(identity);

        GraphQLException? lanzada = await CapturarAsync(() => _query.GetMisPedidos(user, _proyeccion.Object));

        lanzada.Should().NotBeNull("un claim no numérico no identifica a nadie");
        _proyeccion.Verify(r => r.GetMisPedidosAsync(It.IsAny<long>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    /// <summary>
    ///     Ejecuta y devuelve la <see cref="GraphQLException" /> lanzada (o null si no
    ///     lanzó nada): se comprueba que se lanza Y que no se llamó al servicio remoto.
    /// </summary>
    private static async Task<GraphQLException?> CapturarAsync(Func<Task> operacion) {
        try {
            await operacion();
            return null;
        } catch (GraphQLException ex) {
            return ex;
        }
    }
}
