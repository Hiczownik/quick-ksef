using Microsoft.AspNetCore.Mvc;
using QuickKsef.Api.Common;
using QuickKsef.Application.Common;
using QuickKsef.Application.Invoices;
using QuickKsef.Domain.Invoices;

namespace QuickKsef.Api.Invoices;

/// <summary>Sales invoices of the logged-in user.</summary>
[Route("api/invoices")]
public sealed class InvoicesController : ApiControllerBase
{
    [HttpGet]
    [ProducesResponseType<PagedList<InvoiceSummaryDto>>(StatusCodes.Status200OK)]
    public async Task<PagedList<InvoiceSummaryDto>> List(
        [FromQuery] InvoiceStatus? status,
        [FromQuery] DateOnly? issuedFrom,
        [FromQuery] DateOnly? issuedTo,
        [FromQuery] string? search,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        [FromServices] ListInvoicesHandler handler,
        CancellationToken cancellationToken)
    {
        var query = new ListInvoicesQuery(status, issuedFrom, issuedTo, search, page, pageSize);
        return await handler.HandleAsync(query, cancellationToken);
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType<InvoiceDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(Guid id, [FromServices] GetInvoiceHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(id, cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : ToProblem(result.Error!);
    }

    /// <summary>The invoice as a PDF. A draft's PDF is marked "PROJEKT – NIE JEST FAKTURĄ" (draft, not an invoice).</summary>
    [HttpGet("{id:guid}/pdf")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "application/pdf")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Pdf(Guid id, [FromServices] GetInvoicePdfHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(id, cancellationToken);

        return result.IsSuccess
            ? File(result.Value.Content, "application/pdf", result.Value.FileName)
            : ToProblem(result.Error!);
    }

    /// <summary>The issued invoice as FA(3) XML: the structured format KSeF accepts, validated against the official schema.</summary>
    [HttpGet("{id:guid}/xml")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "application/xml")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Xml(Guid id, [FromServices] GetInvoiceXmlHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(id, cancellationToken);

        return result.IsSuccess
            ? File(result.Value.Content, "application/xml", result.Value.FileName)
            : ToProblem(result.Error!);
    }

    /// <summary>Creates a draft. Seller data is copied from the company profile, buyer data from the contractor.</summary>
    [HttpPost]
    [ProducesResponseType<InvoiceDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Create(
        SaveInvoiceRequest request, [FromServices] CreateInvoiceDraftHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(request, cancellationToken);

        return result.IsSuccess
            ? CreatedAtAction(nameof(Get), new { id = result.Value.Id }, result.Value)
            : ToProblem(result.Error!);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType<InvoiceDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update(
        Guid id,
        SaveInvoiceRequest request,
        [FromServices] UpdateInvoiceDraftHandler handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(id, request, cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : ToProblem(result.Error!);
    }

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(
        Guid id, [FromServices] DeleteInvoiceDraftHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(id, cancellationToken);

        return result.IsSuccess ? NoContent() : ToProblem(result.Error!);
    }

    /// <summary>Gives the draft its number and today's issue date. After this, the invoice can't be changed.</summary>
    [HttpPost("{id:guid}/issue")]
    [ProducesResponseType<InvoiceDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Issue(Guid id, [FromServices] IssueInvoiceHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(id, cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : ToProblem(result.Error!);
    }
}
