using CSharpFunctionalExtensions;
using Microsoft.AspNetCore.Mvc;
using TiendaApi.Api.Dtos.Common;
using TiendaApi.Api.Dtos.Proveedores;
using TiendaApi.Api.Errors;
using TiendaApi.Api.Extensions;
using TiendaApi.Api.Services.Proveedores;

namespace TiendaApi.Api.Controllers;

/// <summary>
///     API interna de <c>catalog</c> (rutas <c>/internal/*</c>, R7): la consume
///     <b>statistics</b> (B3) y <b>backup</b> (B4) en el backfill de sus
///     proyecciones.
///     🎓 El listado público de proveedores exige ADMIN a nivel de controlador
///     (los proveedores son datos de gestión, no se exponen) y en el arranque de
///     un agregador no hay JWT que reenviar: medido en B3, la instantánea
///     recibía <c>401</c> y la copia llegaba SIN los proveedores de la semilla.
///     Este snapshot no pide token — solo es accesible por la red interna y no
///     hay ruta en el gateway (R12), igual que <c>/internal/productos</c>.
///     Con <c>?isDeleted=true</c> devuelve también los borrados (B4): el export
///     de backup con <c>incluirBorrados</c> los necesita y el filtro del dueño
///     (<c>IgnoreQueryFilters</c>) vive aquí, no en el cliente.
/// </summary>
[ApiController]
[Route("internal/proveedores")]
[Produces("application/json")]
public class ProveedoresInternalController(
    IProveedorService service,
    ILogger<ProveedoresInternalController> logger) : ControllerBase {
    /// <summary>
    ///     Snapshot completo de proveedores: visibles por defecto, borrados con
    ///     <c>?isDeleted=true</c>.
    ///     🎓 El filtro global del repositorio excluye los borrados; la rama
    ///     <c>isDeleted</c> replica el filtro del listado público (que exige
    ///     ADMIN) para que el snapshot sea idéntico a lo que daba ese listado.
    /// </summary>
    /// <param name="isDeleted">true = solo los borrados lógicos.</param>
    /// <returns>200 con la lista completa.</returns>
    [HttpGet]
    [ProducesResponseType(typeof(List<ProveedorDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<List<ProveedorDto>>> GetSnapshot([FromQuery] bool isDeleted = false) {
        logger.LogDebug("Snapshot interno de proveedores (backfill, borrados={Borrados})", isDeleted);

        if (!isDeleted) {
            Result<IEnumerable<ProveedorDto>, DomainError> resultado = await service.FindAllAsync();

            return resultado.Match(
                proveedores => proveedores.ToList(),
                error => error.ToHttpResult<List<ProveedorDto>>());
        }

        // Borrados: se recorren las páginas (mismo tope de 100 que la API
        // pública) para que el snapshot devuelva el listado ENTERO.
        var borrados = new List<ProveedorDto>();
        for (int page = 0; ; page++) {
            var filtro = new ProveedorFilterDto { IsDeleted = true, Page = page, Size = 100 };
            Result<PagedResult<ProveedorDto>, DomainError> pagina = await service.FindAllPagedAsync(filtro);
            if (pagina.IsFailure) {
                return pagina.Error.ToHttpResult<List<ProveedorDto>>();
            }

            List<ProveedorDto> items = pagina.Value.Items?.ToList() ?? [];
            borrados.AddRange(items);
            if (items.Count < 100) {
                break;
            }
        }

        return borrados;
    }
}
