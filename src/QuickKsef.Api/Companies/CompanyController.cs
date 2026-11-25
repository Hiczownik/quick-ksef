using Microsoft.AspNetCore.Mvc;
using QuickKsef.Api.Common;
using QuickKsef.Application.Companies;

namespace QuickKsef.Api.Companies;

/// <summary>The logged-in user's own company (the seller on their invoices).</summary>
[Route("api/company")]
public sealed class CompanyController : ApiControllerBase
{
    [HttpGet]
    [ProducesResponseType<CompanyDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get([FromServices] GetMyCompanyHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : ToProblem(result.Error!);
    }

    /// <summary>Creates the company on the first call, updates it on later calls.</summary>
    [HttpPut]
    [ProducesResponseType<CompanyDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Save(
        SaveMyCompanyCommand command,
        [FromServices] SaveMyCompanyHandler handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(command, cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : ToProblem(result.Error!);
    }
}
