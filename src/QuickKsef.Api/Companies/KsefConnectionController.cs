using Microsoft.AspNetCore.Mvc;
using QuickKsef.Api.Common;
using QuickKsef.Application.Ksef;

namespace QuickKsef.Api.Companies;

/// <summary>The company's connection to KSeF: a KSeF token, stored encrypted, that lets the app send invoices.</summary>
[Route("api/company/ksef")]
public sealed class KsefConnectionController : ApiControllerBase
{
    [HttpGet]
    [ProducesResponseType<KsefConnectionDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get([FromServices] GetKsefConnectionHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ToProblem(result.Error!);
    }

    /// <summary>Saves a KSeF token generated in the Ministry's app, after checking with KSeF that it works.</summary>
    [HttpPut]
    [ProducesResponseType<KsefConnectionDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Connect(
        ConnectKsefRequest request, [FromServices] ConnectKsefHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(request, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ToProblem(result.Error!);
    }

    /// <summary>TEST environment only: creates a token with a self-signed certificate and saves it.</summary>
    [HttpPost("test-token")]
    [ProducesResponseType<KsefConnectionDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> CreateTestToken(
        [FromServices] CreateKsefTestTokenHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ToProblem(result.Error!);
    }

    [HttpDelete]
    [ProducesResponseType<KsefConnectionDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Disconnect([FromServices] DisconnectKsefHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ToProblem(result.Error!);
    }
}
