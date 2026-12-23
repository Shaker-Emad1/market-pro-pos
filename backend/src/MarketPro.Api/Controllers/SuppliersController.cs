using System.Security.Claims;
using MarketPro.Application.Common;
using MarketPro.Application.Purchasing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MarketPro.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/suppliers")]
public class SuppliersController : ControllerBase
{
    private readonly ISupplierService _svc;
    public SuppliersController(ISupplierService svc) => _svc = svc;

    [HttpGet]
    public Task<PagedResult<SupplierDto>> Get([FromQuery] SupplierQuery query, CancellationToken ct)
        => _svc.GetAsync(query, ct);

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<SupplierDto>> GetById(Guid id, CancellationToken ct)
    {
        var s = await _svc.GetByIdAsync(id, ct);
        return s is null ? NotFound() : Ok(s);
    }

    [HttpPost]
    public async Task<ActionResult<SupplierDto>> Create([FromBody] CreateSupplierDto dto, CancellationToken ct)
    {
        var res = await _svc.CreateAsync(dto, ct);
        if (!res.Success) return BadRequest(new { error = res.Error });
        return Ok(res.Data);
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<SupplierDto>> Update(Guid id, [FromBody] UpdateSupplierDto dto, CancellationToken ct)
    {
        var res = await _svc.UpdateAsync(id, dto, ct);
        if (!res.Success) return BadRequest(new { error = res.Error });
        return Ok(res.Data);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var ok = await _svc.DeleteAsync(id, ct);
        return ok ? NoContent() : BadRequest(new { error = "لا يمكن حذف مورد له فواتير شراء" });
    }

    [HttpPost("{id:guid}/pay")]
    public async Task<ActionResult<SupplierDto>> Pay(Guid id, [FromBody] SupplierPaymentDto dto, CancellationToken ct)
    {
        var res = await _svc.PayAsync(id, dto.Amount, dto.Notes, ct);
        if (!res.Success) return BadRequest(new { error = res.Error });
        return Ok(res.Data);
    }

    [HttpGet("{id:guid}/invoices")]
    public Task<PagedResult<SupplierPaymentHistoryDto>> History(Guid id, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
        => _svc.GetHistoryAsync(id, page, pageSize, ct);
}

public record SupplierPaymentDto(decimal Amount, string? Notes);

[ApiController]
[Authorize]
[Route("api/purchases")]
public class PurchasesController : ControllerBase
{
    private readonly IPurchaseService _svc;
    public PurchasesController(IPurchaseService svc) => _svc = svc;

    [HttpGet]
    public Task<PagedResult<PurchaseListDto>> Get([FromQuery] PurchaseQuery query, CancellationToken ct)
        => _svc.GetAsync(query, ct);

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<PurchaseDetailDto>> GetById(Guid id, CancellationToken ct)
    {
        var p = await _svc.GetByIdAsync(id, ct);
        return p is null ? NotFound() : Ok(p);
    }

    [HttpPost]
    public async Task<ActionResult<PurchaseDetailDto>> Create([FromBody] CreatePurchaseRequest req, CancellationToken ct)
    {
        var sub = User.FindFirstValue(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)
                  ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(sub, out var userId)) return Unauthorized();

        var res = await _svc.CreateAsync(req, userId, ct);
        if (!res.Success) return BadRequest(new { error = res.Error });
        return Ok(res.Data);
    }
}
