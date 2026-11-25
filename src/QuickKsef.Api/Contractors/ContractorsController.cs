using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using QuickKsef.Api.Auth;
using QuickKsef.Api.Common;
using QuickKsef.Application.Common;
using QuickKsef.Application.Contractors;

namespace QuickKsef.Api.Contractors;

/// <summary>The logged-in user's contractors (the buyers on their invoices).</summary>
[Route("api/contractors")]
public sealed class ContractorsController : ApiControllerBase
{
    [HttpGet]
    [ProducesResponseType<PagedList<ContractorDto>>(StatusCodes.Status200OK)]
    public async Task<PagedList<ContractorDto>> List(
        [FromQuery] string? search,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        [FromServices] ListContractorsHandler handler,
        CancellationToken cancellationToken)
    {
        return await handler.HandleAsync(new ListContractorsQuery(search, page, pageSize), cancellationToken);
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType<ContractorDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(
        Guid id, [FromServices] GetContractorHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(id, cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : ToProblem(result.Error!);
    }

    [HttpPost]
    [ProducesResponseType<ContractorDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create(
        SaveContractorRequest request, [FromServices] CreateContractorHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(request, cancellationToken);

        return result.IsSuccess
            ? CreatedAtAction(nameof(Get), new { id = result.Value.Id }, result.Value)
            : ToProblem(result.Error!);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType<ContractorDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update(
        Guid id,
        SaveContractorRequest request,
        [FromServices] UpdateContractorHandler handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(id, request, cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : ToProblem(result.Error!);
    }

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(
        Guid id, [FromServices] DeleteContractorHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(id, cancellationToken);

        return result.IsSuccess ? NoContent() : ToProblem(result.Error!);
    }

    /// <summary>
    /// Finds a business in the Ministry of Finance VAT register (Biała lista) by NIP,
    /// to fill in the contractor form. Nothing is saved.
    /// </summary>
    [HttpGet("lookup")]
    [EnableRateLimiting(RateLimitPolicies.VatLookup)]
    [ProducesResponseType<VatSubject>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Lookup(
        [FromQuery] string? nip, [FromServices] LookupContractorHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(nip, cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : ToProblem(result.Error!);
    }
}
