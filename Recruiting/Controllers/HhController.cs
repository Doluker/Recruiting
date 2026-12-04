using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Recruiting.Interfaces;
using Recruiting.Shared.DTOs;

namespace Recruiting.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class HhController(IHhService hhService) : ControllerBase
{
    [HttpGet("status")]
    public async Task<ActionResult<HhStatusDTO>> GetStatus(CancellationToken ct)
    {
        var status = await hhService.GetStatusAsync(ct);
        return Ok(status);
    }

    [HttpPost("sync")]
    public async Task<ActionResult<HhSyncResultDTO>> Sync(CancellationToken ct)
    {
        var result = await hhService.SyncAsync(ct);
        return Ok(result);
    }

    [HttpGet("public-vacancies")]
    public async Task<ActionResult<HhPublicVacancySearchResult>> SearchPublicVacancies(
        [FromQuery] string? query,
        [FromQuery, Range(1, int.MaxValue)] int page = 1,
        [FromQuery, Range(1, 100)] int perPage = 10,
        CancellationToken ct = default)
    {
        var result = await hhService.SearchPublicVacanciesAsync(query ?? string.Empty, page, perPage, ct);
        return Ok(result);
    }

    [HttpPost("public-vacancies/{hhVacancyId}/import")]
    public async Task<IActionResult> ImportPublicVacancy(string hhVacancyId, CancellationToken ct)
    {
        var (success, error, vacancyId) = await hhService.ImportPublicVacancyAsync(hhVacancyId, ct);
        if (!success)
            return BadRequest(new ApiError("HH_IMPORT_FAILED", error ?? "Не удалось импортировать вакансию с hh.ru"));

        return Ok(new OperationResult(true, "Вакансия импортирована с hh.ru", vacancyId));
    }

    [HttpGet("oauth/url")]
    public IActionResult GetOAuthUrl() => BuildOAuthUrlResponse(isLoginFlow: false);

    [HttpGet("oauth/login-url")]
    [AllowAnonymous]
    public IActionResult GetOAuthLoginUrl() => BuildOAuthUrlResponse(isLoginFlow: true);

    [HttpGet("oauth/callback")]
    [AllowAnonymous]
    public async Task<IActionResult> OAuthCallback(
        [FromQuery] string? code,
        [FromQuery] string? state,
        [FromQuery] string? error,
        CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(error) || string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(state))
        {
            var reason = Uri.EscapeDataString(error ?? "access_denied");
            return LocalRedirect($"/settings?hh=error&reason={reason}");
        }

        var (success, isLoginFlow, redirectPath, errMsg) = await hhService.HandleOAuthCallbackAsync(code, state, ct);
        if (!success)
        {
            var errTarget = isLoginFlow ? "/login" : "/settings";
            var reason = Uri.EscapeDataString(errMsg ?? "token_exchange_failed");
            return LocalRedirect($"{errTarget}?hh=error&reason={reason}");
        }

        var target = redirectPath ?? (isLoginFlow ? "/workspace" : "/settings?hh=connected");
        return Url.IsLocalUrl(target) ? LocalRedirect(target) : LocalRedirect("/workspace");
    }

    private IActionResult BuildOAuthUrlResponse(bool isLoginFlow)
    {
        var (success, url, error) = hhService.GetOAuthAuthorizeUrl(isLoginFlow);
        if (!success || string.IsNullOrWhiteSpace(url))
            return BadRequest(new ApiError("HH_OAUTH_NOT_CONFIGURED", error ?? "OAuth hh.ru не настроен"));

        return Ok(new { url });
    }
}