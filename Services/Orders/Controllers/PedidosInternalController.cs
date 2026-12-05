using CSharpFunctionalExtensions;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using TiendaApi.Api.Dtos.Pedidos;
using TiendaApi.Api.Errors;
using TiendaApi.Api.MediatR.Pedidos.Queries;

namespace TiendaApi.Api.Controllers;

/// <summary>
///     API interna de <c>orders</c> (ruta <c>/internal/pedidos</c>, R7): solo
///     red interna, sin JWT y **sin fila en el gateway**, igual que las rutas
///     internas de catalog/identity (ver [38](38-comunicacion-microservicios)).
///     🎓 Existe por una razón muy concreta de la Fase B (B2): la proyección de
///     graphql arranca VACÍA y necesita una <b>instantánea</b> de los pedidos ya
///     sembrados — la misma idea del backfill con el que graphql importa el
///     catálogo. Se hace por pull y no porque orders empuje los eventos, porque
///     al arrancar la cola de graphql <b>aún no existe</b> y RabbitMQ descarta
///     los mensajes publicados sin binding (drift medido: 7 pedidos en orders y
///     4 en la proyección).
/// </summary>
[ApiController]
[Route("internal/pedidos")]
[Produces("application/json")]
public class PedidosInternalController(
    IMediator mediator,
    ILogger<PedidosInternalController> logger
) : ControllerBase {
    /// <summary>
    ///     Devuelve todos los pedidos visibles para que graphql importe su
    ///     instantánea de proyección.
    /// </summary>
    /// <returns>200 con la lista, o 400 con el error del dominio.</returns>
    [HttpGet]
    [ProducesResponseType(typeof(IEnumerable<PedidoDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IEnumerable<PedidoDto>>> GetAll(CancellationToken cancellationToken) {
        logger.LogDebug("Instantánea de pedidos solicitada (proyección de graphql)");

        Result<IEnumerable<PedidoDto>, DomainError> resultado =
            await mediator.Send(new GetAllPedidosListQuery(), cancellationToken);

        if (resultado.IsFailure) {
            return BadRequest(new { message = resultado.Error.Message });
        }

        return Ok(resultado.Value);
    }
}
