using CSharpFunctionalExtensions;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Moq;
using TiendaApi.Api.Controllers;
using TiendaApi.Api.Dtos.Common;
using TiendaApi.Api.Dtos.Proveedores;
using TiendaApi.Api.Errors;
using TiendaApi.Api.Services.Proveedores;

namespace TiendaApi.Tests.Unit.Controllers;

/// <summary>
///     Tests del endpoint interno de <b>proveedores</b> (Fase B · B3): lo consume
///     el backfill de statistics. 🎓 El listado público exige ADMIN y en el
///     arranque de statistics no hay JWT que reenviar — medido en B3, la
///     instantánea recibía 401 y la copia llegaba sin los proveedores de la
///     semilla. Aquí se comprueba que devuelve la lista completa.
/// </summary>
public class ProveedoresInternalControllerTests {
    private ProveedoresInternalController _controller = null!;

    // Se recrean en [SetUp]: cada test parte de mocks limpios (NUnit reutiliza
    // la instancia del fixture).
    private Mock<IProveedorService> _service = null!;

    [SetUp]
    public void SetUp() {
        _service = new Mock<IProveedorService>();

        _controller = new ProveedoresInternalController(
            _service.Object, Mock.Of<ILogger<ProveedoresInternalController>>());
    }

    [Test]
    public async Task GetSnapshot_DevuelveLaListaCompleta() {
        _service.Setup(s => s.FindAllAsync()).ReturnsAsync(
            Result.Success<IEnumerable<ProveedorDto>, DomainError>(
            [
                new ProveedorDto("Distribuc01", "Distribuciones DAW", null, null, DateTime.UtcNow, DateTime.UtcNow),
                new ProveedorDto("Editorial01", "Editorial Código Limpio", null, null, DateTime.UtcNow, DateTime.UtcNow)
            ]));

        ActionResult<List<ProveedorDto>> result = await _controller.GetSnapshot();

        result.Result.Should().BeNull("con éxito no hay resultado de error");
        result.Value.Should().NotBeNull();
        List<ProveedorDto> lista = result.Value!;
        lista.Should().HaveCount(2, "el backfill necesita el listado entero en una sola llamada");
        lista.Select(p => p.Codigo).Should().BeEquivalentTo("Distribuc01", "Editorial01");
    }

    [Test]
    public async Task GetSnapshot_Vacio_DevuelveListaEnVacia() {
        _service.Setup(s => s.FindAllAsync()).ReturnsAsync(
            Result.Success<IEnumerable<ProveedorDto>, DomainError>([]));

        ActionResult<List<ProveedorDto>> result = await _controller.GetSnapshot();

        // Sin proveedores la proyección queda vacía (se reintenta en el
        // próximo arranque), no un error: la instantánea es tolerante.
        result.Value.Should().BeEmpty();
        result.Result.Should().BeNull();
    }

    [Test]
    public async Task GetSnapshot_ConIsDeleted_DevuelveSoloLosBorrados() {
        // B4: el export de backup con incluirBorrados necesita los borrados y
        // el listado público exige ADMIN — la rama isDeleted replica aquí el
        // filtro del dueño (IgnoreQueryFilters), recorriendo sus páginas.
        _service.Setup(s => s.FindAllPagedAsync(It.IsAny<ProveedorFilterDto>()))
            .ReturnsAsync(Result.Success<PagedResult<ProveedorDto>, DomainError>(
                new PagedResult<ProveedorDto> {
                    Items = [new ProveedorDto("Borrado01", "Borrado", null, null,
                        DateTime.UtcNow, DateTime.UtcNow)],
                    TotalCount = 1,
                    Page = 1,
                    PageSize = 100
                }));

        ActionResult<List<ProveedorDto>> result = await _controller.GetSnapshot(isDeleted: true);

        result.Result.Should().BeNull();
        result.Value.Should().ContainSingle()
            .Which.Codigo.Should().Be("Borrado01");
        _service.Verify(s => s.FindAllPagedAsync(
                It.Is<ProveedorFilterDto>(f => f.IsDeleted == true)),
            Times.Once, "el filtro lo pide el snapshot, no el cliente");
        _service.Verify(s => s.FindAllAsync(), Times.Never, "con isDeleted no pasa por la ruta de visibles");
    }
}
