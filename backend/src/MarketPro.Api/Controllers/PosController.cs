using System.Security.Claims;
using MarketPro.Application.Common;
using MarketPro.Application.Pos;
using MarketPro.Application.Pos.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MarketPro.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/pos")]
public class PosController : ControllerBase
{
    private readonly IPosService _pos;
    public PosController(IPosService pos) => _pos = pos;

    [HttpGet("categories")]
    public Task<List<PosCategoryDto>> Categories(CancellationToken ct) => _pos.GetCategoriesAsync(ct);

    [HttpGet("products")]
    public Task<List<PosProductDto>> Products([FromQuery] string? q, [FromQuery] Guid? categoryId, CancellationToken ct)
        => _pos.SearchProductsAsync(q, categoryId, ct);

    [HttpGet("products/by-barcode/{barcode}")]
    public async Task<ActionResult<PosProductDto>> ByBarcode(string barcode, CancellationToken ct)
    {
        var p = await _pos.GetByBarcodeAsync(barcode, ct);
        return p is null ? NotFound() : Ok(p);
    }

    [HttpPost("sales")]
    public async Task<ActionResult<SaleSummaryDto>> CreateSale([FromBody] CreateSaleRequest req, CancellationToken ct)
    {
        var cashierId = CurrentUserId();
        if (cashierId == Guid.Empty) return Unauthorized();

        var result = await _pos.CreateSaleAsync(req, cashierId, ct);
        if (!result.Success) return BadRequest(new { error = result.Error });
        return Ok(result.Data);
    }

    [HttpGet("sales")]
    public Task<PagedResult<SaleListDto>> GetSales([FromQuery] SaleQuery query, CancellationToken ct)
        => _pos.GetSalesAsync(query, ct);

    [HttpGet("sales/{id:guid}")]
    public async Task<ActionResult<SaleDetailDto>> GetSale(Guid id, CancellationToken ct)
    {
        var sale = await _pos.GetSaleAsync(id, ct);
        return sale is null ? NotFound() : Ok(sale);
    }

    [HttpPost("sales/{id:guid}/returns")]
    public async Task<ActionResult<SaleReturnResultDto>> Return(Guid id, [FromBody] CreateReturnRequest req, CancellationToken ct)
    {
        var userId = CurrentUserId();
        if (userId == Guid.Empty) return Unauthorized();

        var result = await _pos.ReturnAsync(id, req, userId, ct);
        if (!result.Success) return BadRequest(new { error = result.Error });
        return Ok(result.Data);
    }

    [HttpPost("sales/{id:guid}/cancel")]
    public async Task<ActionResult<SaleReturnResultDto>> Cancel(Guid id, [FromBody] CancelSaleRequest? req, CancellationToken ct)
    {
        var userId = CurrentUserId();
        if (userId == Guid.Empty) return Unauthorized();

        var result = await _pos.CancelSaleAsync(id, req?.Reason, userId, ct);
        if (!result.Success) return BadRequest(new { error = result.Error });
        return Ok(result.Data);
    }

    private Guid CurrentUserId()
    {
        var sub = User.FindFirstValue(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)
                  ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(sub, out var guid) ? guid : Guid.Empty;
    }
}

public record CancelSaleRequest(string? Reason);
