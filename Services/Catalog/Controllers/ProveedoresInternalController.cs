using CSharpFunctionalExtensions;
using Microsoft.AspNetCore.Mvc;
using TiendaApi.Api.Dtos.Proveedores;
using TiendaApi.Api.Errors;
using TiendaApi.Api.Extensions;
using TiendaApi.Api.Services.Proveedores;

namespace TiendaApi.Api.Controllers;

/// <summary>
///     API interna de <c>catalog</c> (rutas <c>/internal/*</c>, R7): la consume
///     <b>statistics</b> en el backfill de su proyección (Fase B · B3).
///     🎓 El listado público de proveedores exige ADMIN a nivel de controlador
///     (los proveedores son datos de gestión, no se exponen) y en el arranque de
///     statistics no hay JWT que reenviar: medido en B3, la instantánea recibía
///     <c>401</c> y la copia llegaba SIN los proveedores de la semilla. Este
///     snapshot no pide token — solo es accesible por la red interna y no hay
///     ruta en el gateway (R12), igual que <c>/internal/productos</c>.
/// </summary>
[ApiController]
[Route("internal/proveedores")]
[Produces("application/json")]
public class ProveedoresInternalController(
    IProveedorService service,
    ILogger<ProveedoresInternalController> logger) : ControllerBase {
    /// <summary>
    ///     Snapshot completo de proveedores visibles.
    ///     🎓 El filtro global del repositorio excluye los borrados: devuelve
    ///     exactamente los mismos datos que el listado público (solo que sin
    ///     autorización, porque está detrás de la red interna).
    /// </summary>
    /// <returns>200 con la lista completa.</returns>
    [HttpGet]
    [ProducesResponseType(typeof(List<ProveedorDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<List<ProveedorDto>>> GetSnapshot() {
        logger.LogDebug("Snapshot interno de proveedores (backfill de statistics)");

        Result<IEnumerable<ProveedorDto>, DomainError> resultado = await service.FindAllAsync();

        return resultado.Match(
            proveedores => proveedores.ToList(),
            error => error.ToHttpResult<List<ProveedorDto>>());
    }
}
