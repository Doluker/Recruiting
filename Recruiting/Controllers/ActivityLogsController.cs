using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Recruiting.Interfaces;
using Recruiting.Shared.DTOs;

namespace Recruiting.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class ActivityLogsController : ControllerBase
{
    private readonly IActivityLogService _activityLogService;

    public ActivityLogsController(IActivityLogService activityLogService)
    {
        _activityLogService = activityLogService;
    }

    [HttpGet]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<PagedResult<ActivityLogDTO>>> GetAll([FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken ct = default)
    {
        var result = await _activityLogService.GetLogsAsync(new ActivityLogFilter(null, null, null, null, null, page, pageSize), ct);
        return Ok(result);
    }

    public record LogContactRequest(string Channel, int CandidateId, string? Details = null);

    [HttpPost("contact")]
    public async Task<IActionResult> LogContact([FromBody] LogContactRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Channel))
            return BadRequest();

        await _activityLogService.LogAsync(
            $"Связь с кандидатом ({request.Channel.Trim()})",
            "Candidate",
            request.CandidateId,
            request.Details,
            ct: ct);

        return Ok();
    }
}
