using System.Security.Claims;
using MarketPro.Application.Common;
using MarketPro.Application.Shifts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MarketPro.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/shifts")]
public class ShiftsController : ControllerBase
{
    private readonly IShiftService _svc;
    public ShiftsController(IShiftService svc) => _svc = svc;

    [HttpGet("current")]
    public async Task<ActionResult<ShiftSummaryDto>> Current(CancellationToken ct)
    {
        var s = await _svc.GetCurrentAsync(ct);
        return s is null ? NoContent() : Ok(s);
    }

    [HttpPost("open")]
    public async Task<ActionResult<ShiftSummaryDto>> Open([FromBody] OpenShiftRequest req, CancellationToken ct)
    {
        var userId = CurrentUserId();
        if (userId == Guid.Empty) return Unauthorized();

        var res = await _svc.OpenAsync(req, userId, ct);
        if (!res.Success) return BadRequest(new { error = res.Error });
        return Ok(res.Data);
    }

    [HttpPost("{id:guid}/expenses")]
    public async Task<ActionResult<CashExpenseDto>> AddExpense(Guid id, [FromBody] CreateExpenseRequest req, CancellationToken ct)
    {
        var userId = CurrentUserId();
        if (userId == Guid.Empty) return Unauthorized();

        var res = await _svc.AddExpenseAsync(id, req, userId, ct);
        if (!res.Success) return BadRequest(new { error = res.Error });
        return Ok(res.Data);
    }

    [HttpPost("{id:guid}/close")]
    public async Task<ActionResult<ShiftSummaryDto>> Close(Guid id, [FromBody] CloseShiftRequest req, CancellationToken ct)
    {
        var userId = CurrentUserId();
        if (userId == Guid.Empty) return Unauthorized();

        var res = await _svc.CloseAsync(id, req, userId, ct);
        if (!res.Success) return BadRequest(new { error = res.Error });
        return Ok(res.Data);
    }

    [HttpGet]
    public Task<PagedResult<ShiftSummaryDto>> History([FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
        => _svc.GetHistoryAsync(page, pageSize, ct);

    private Guid CurrentUserId()
    {
        var sub = User.FindFirstValue(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)
                  ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(sub, out var guid) ? guid : Guid.Empty;
    }
}
