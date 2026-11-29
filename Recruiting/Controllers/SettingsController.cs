using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Recruiting.Interfaces;
using Recruiting.Shared.DTOs;

namespace Recruiting.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class SettingsController : ControllerBase
{
    private readonly IUserSettingsService _settingsService;

    public SettingsController(IUserSettingsService settingsService)
    {
        _settingsService = settingsService;
    }

    [HttpGet]
    public async Task<ActionResult<UserSettingsDTO>> Get(CancellationToken ct)
    {
        var result = await _settingsService.GetSettingsAsync(ct);
        return Ok(result);
    }

    [HttpPut]
    public async Task<ActionResult<UserSettingsDTO>> Update([FromBody] UpdateUserSettingsRequest request, CancellationToken ct)
    {
        var result = await _settingsService.UpdateSettingsAsync(request, ct);
        return Ok(result);
    }

    [HttpDelete("hh-token")]
    public async Task<ActionResult<OperationResult>> DeleteHhToken(CancellationToken ct)
    {
        await _settingsService.DeleteHhTokenAsync(ct);
        return Ok(new OperationResult(true, "Токен hh.ru удалён"));
    }
}
