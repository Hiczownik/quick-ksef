using Microsoft.AspNetCore.Mvc;
using QuickKsef.Api.Common;
using QuickKsef.Application.Dashboard;

namespace QuickKsef.Api.Dashboard;

/// <summary>The start page's numbers for the logged-in user.</summary>
[Route("api/dashboard")]
public sealed class DashboardController : ApiControllerBase
{
    [HttpGet]
    [ProducesResponseType<DashboardDto>(StatusCodes.Status200OK)]
    public Task<DashboardDto> Get([FromServices] GetDashboardHandler handler, CancellationToken cancellationToken) =>
        handler.HandleAsync(cancellationToken);
}
