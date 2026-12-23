using MarketPro.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MarketPro.Api.Controllers;

/// <summary>
/// إعادة الديمو لحالته الأصلية قبل أي عرض على عميل: بتمسح حركة البيع والشراء
/// والمخزون والعملاء والموردين، وبعدها بتعيد زرع كتالوج الديمو (55 صنف، عملاء،
/// 7 أيام مبيعات، موردين، وردية). المستخدمين (admin/cashier) مش بيتمسحوا.
///
/// آمنة عن قصد: POST بس، ومحتاجة توكن تأكيد، وتعيد نفس الحالة كل مرة.
/// </summary>
[ApiController]
[Route("api/demo")]
public class DemoController : ControllerBase
{
    private const string ConfirmToken = "RESET-DEMO-DATA";
    private readonly AppDbContext _db;
    private readonly ILogger<DemoController> _log;

    public DemoController(AppDbContext db, ILogger<DemoController> log)
    {
        _db = db;
        _log = log;
    }

    [HttpPost("reset")]
    public async Task<ActionResult> Reset([FromQuery] string? confirm, CancellationToken ct)
    {
        if (!string.Equals(confirm, ConfirmToken, StringComparison.Ordinal))
            return BadRequest(new { error = "confirm token required", hint = "POST /api/demo/reset?confirm=" + ConfirmToken });

        // صور المنتجات جزء من شكل الديمو (اترفعت يدويًا)، فبنحفظها قبل المسح
        // ونرجّعها بعد الزرع عشان الريسِت مايمسحهاش.
        var images = await _db.Products.IgnoreQueryFilters()
            .Where(p => p.ImageUrl != null && p.ImageUrl != "")
            .Select(p => new { p.Sku, p.ImageUrl })
            .ToListAsync(ct);

        // الترتيب بيمشي من الأبناء للآباء عشان قيود المفاتيح الأجنبية.
        await _db.SaleReturnItems.ExecuteDeleteAsync(ct);
        await _db.SaleReturns.ExecuteDeleteAsync(ct);
        await _db.SalePayments.ExecuteDeleteAsync(ct);
        await _db.SaleItems.ExecuteDeleteAsync(ct);
        await _db.Sales.IgnoreQueryFilters().ExecuteDeleteAsync(ct);
        await _db.PurchaseItems.ExecuteDeleteAsync(ct);
        await _db.PurchaseInvoices.ExecuteDeleteAsync(ct);
        await _db.InventoryMovements.ExecuteDeleteAsync(ct);
        await _db.CashExpenses.ExecuteDeleteAsync(ct);
        await _db.Shifts.ExecuteDeleteAsync(ct);
        await _db.Products.IgnoreQueryFilters().ExecuteDeleteAsync(ct);
        await _db.Categories.ExecuteDeleteAsync(ct);
        await _db.Customers.IgnoreQueryFilters().ExecuteDeleteAsync(ct);
        await _db.Suppliers.IgnoreQueryFilters().ExecuteDeleteAsync(ct);

        await DbSeeder.SeedAsync(_db);

        if (images.Count > 0)
        {
            var fresh = await _db.Products.IgnoreQueryFilters().ToListAsync(ct);
            var bySku = fresh.GroupBy(p => p.Sku).ToDictionary(g => g.Key, g => g.First());
            foreach (var img in images)
                if (bySku.TryGetValue(img.Sku, out var prod))
                    prod.ImageUrl = img.ImageUrl;
            await _db.SaveChangesAsync(ct);
        }

        var products = await _db.Products.IgnoreQueryFilters().CountAsync(ct);
        var sales = await _db.Sales.IgnoreQueryFilters().CountAsync(ct);
        var customers = await _db.Customers.IgnoreQueryFilters().CountAsync(ct);
        _log.LogInformation("Demo reset: {Products} products, {Sales} sales, {Customers} customers", products, sales, customers);

        return Ok(new
        {
            ok = true,
            at = DateTime.UtcNow,
            products,
            sales,
            customers,
            suppliers = await _db.Suppliers.IgnoreQueryFilters().CountAsync(ct),
            shifts = await _db.Shifts.CountAsync(ct)
        });
    }
}
