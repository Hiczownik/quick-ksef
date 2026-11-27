using Microsoft.AspNetCore.Mvc;
using QuickKsef.Api.Common;
using QuickKsef.Application.Common;
using QuickKsef.Application.Invoices;
using QuickKsef.Application.Ksef;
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
        [FromQuery] PaymentFilter? payment,
        [FromServices] ListInvoicesHandler handler,
        CancellationToken cancellationToken)
    {
        var query = new ListInvoicesQuery(status, issuedFrom, issuedTo, search, page, pageSize, payment);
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

    /// <summary>
    /// Queues an issued invoice for KSeF. Sending and the status checks run in the background;
    /// the invoice's "ksef" field shows the progress.
    /// </summary>
    [HttpPost("{id:guid}/ksef")]
    [ProducesResponseType<InvoiceDto>(StatusCodes.Status202Accepted)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> SendToKsef(
        Guid id, [FromServices] QueueInvoiceForKsefHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(id, cancellationToken);
        return result.IsSuccess
            ? AcceptedAtAction(nameof(Get), new { id }, result.Value)
            : ToProblem(result.Error!);
    }

    /// <summary>The UPO: KSeF's official confirmation of receipt, an XML signed by the Ministry of Finance.</summary>
    [HttpGet("{id:guid}/upo")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "application/xml")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Upo(Guid id, [FromServices] GetInvoiceUpoHandler handler, CancellationToken cancellationToken)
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

    /// <summary>Records that the buyer paid the invoice, and when. Can be changed or taken back later.</summary>
    [HttpPut("{id:guid}/payment")]
    [ProducesResponseType<InvoiceDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> MarkPaid(
        Guid id,
        MarkInvoicePaidCommand command,
        [FromServices] MarkInvoicePaidHandler handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(id, command, cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : ToProblem(result.Error!);
    }

    /// <summary>Marks the invoice as unpaid again, e.g. after marking the wrong one.</summary>
    [HttpDelete("{id:guid}/payment")]
    [ProducesResponseType<InvoiceDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> MarkUnpaid(
        Guid id, [FromServices] MarkInvoiceUnpaidHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(id, cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : ToProblem(result.Error!);
    }

    /// <summary>
    /// Starts a correction of an issued invoice: a draft with the invoice's current lines, to be changed and issued
    /// (POST /api/invoices/{correctionId}/issue) like any draft.
    /// </summary>
    [HttpPost("{id:guid}/corrections")]
    [ProducesResponseType<InvoiceDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateCorrection(
        Guid id, [FromServices] CreateCorrectionHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(id, cancellationToken);

        return result.IsSuccess
            ? CreatedAtAction(nameof(Get), new { id = result.Value.Id }, result.Value)
            : ToProblem(result.Error!);
    }

    /// <summary>Saves a correction draft: the reason and the lines after the correction.</summary>
    [HttpPut("{id:guid}/correction")]
    [ProducesResponseType<InvoiceDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateCorrection(
        Guid id,
        UpdateCorrectionRequest request,
        [FromServices] UpdateCorrectionHandler handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(id, request, cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : ToProblem(result.Error!);
    }
}
