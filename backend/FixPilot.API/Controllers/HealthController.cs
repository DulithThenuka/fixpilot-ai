using Microsoft.AspNetCore.Mvc;

namespace FixPilot.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class HealthController : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(HealthResponse), StatusCodes.Status200OK)]
    public ActionResult<HealthResponse> Get() =>
        Ok(new HealthResponse("healthy", "FixPilot API", DateTimeOffset.UtcNow));
}

public sealed record HealthResponse(string Status, string Service, DateTimeOffset Timestamp);
