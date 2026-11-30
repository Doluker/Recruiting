using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Recruiting.Interfaces;
using Recruiting.Shared.DTOs;

namespace Recruiting.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class LettersController : ControllerBase
{
    private readonly ILetterService _letterService;

    public LettersController(ILetterService letterService)
    {
        _letterService = letterService;
    }

    [HttpGet]
    public async Task<ActionResult<PagedResult<LetterDTO>>> GetAll([FromQuery] LetterFilter filter, CancellationToken ct)
    {
        var result = await _letterService.GetLettersAsync(filter, ct);
        return Ok(result);
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateLetterRequest request, CancellationToken ct)
    {
        var (success, error, id) = await _letterService.CreateLetterAsync(request, ct);
        if (!success)
            return BadRequest(new ApiError("CREATE_LETTER_FAILED", error ?? "Ошибка создания письма"));
        return Ok(new OperationResult(true, "Письмо создано", id));
    }

    [HttpPost("{id:int}/send")]
    public async Task<IActionResult> Send(int id, CancellationToken ct)
    {
        var (success, error) = await _letterService.SendLetterAsync(id, ct);
        if (!success)
            return BadRequest(new ApiError("SEND_LETTER_FAILED", error ?? "Ошибка отправки"));
        return Ok(new OperationResult(true, "Письмо отправлено", id));
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var (success, error) = await _letterService.DeleteLetterAsync(id, ct);
        if (!success)
            return BadRequest(new ApiError("DELETE_LETTER_FAILED", error ?? "Ошибка удаления"));
        return Ok(new OperationResult(true, "Письмо удалено", id));
    }
}
