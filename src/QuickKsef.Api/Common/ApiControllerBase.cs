using Microsoft.AspNetCore.Mvc;
using QuickKsef.Domain.Common;

namespace QuickKsef.Api.Common;

// No [Produces("application/json")] here: it would also force errors to "application/json"
// instead of RFC 9457's "application/problem+json", and break file downloads like the invoice PDF.
[ApiController]
public abstract class ApiControllerBase : ControllerBase
{
    /// <summary>Turns an expected failure into an RFC 9457 problem details response.</summary>
    protected ObjectResult ToProblem(Error error)
    {
        var status = error.Type switch
        {
            ErrorType.Validation => StatusCodes.Status400BadRequest,
            ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
            ErrorType.NotFound => StatusCodes.Status404NotFound,
            ErrorType.Conflict => StatusCodes.Status409Conflict,
            ErrorType.Unavailable => StatusCodes.Status503ServiceUnavailable,
            _ => StatusCodes.Status500InternalServerError,
        };

        var problem = error.Details is null
            ? ProblemDetailsFactory.CreateProblemDetails(HttpContext, status, title: error.Message)
            : ProblemDetailsFactory.CreateValidationProblemDetails(
                HttpContext, ToModelState(error.Details), status, title: error.Message);

        problem.Extensions["code"] = error.Code;

        return new ObjectResult(problem) { StatusCode = status };
    }

    private static Microsoft.AspNetCore.Mvc.ModelBinding.ModelStateDictionary ToModelState(
        IReadOnlyDictionary<string, string[]> details)
    {
        var modelState = new Microsoft.AspNetCore.Mvc.ModelBinding.ModelStateDictionary();
        foreach (var (field, messages) in details)
        {
            foreach (var message in messages)
            {
                modelState.AddModelError(field, message);
            }
        }

        return modelState;
    }
}
