using MarketPro.Application.Common.Interfaces;
using MarketPro.Domain.Entities;
using MarketPro.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MarketPro.Api.Controllers;

/// <summary>
/// One-off data repair for the QA pass on 2026-12-23: removes the invoices that
/// run created (they all carry a "QA" note) and restores the stock and the
/// customer balance they moved. Narrow by design, admin only, and it has to be
/// asked for explicitly with the confirm token.
/// </summary>
[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/maintenance")]
public class MaintenanceController : ControllerBase
{
    private const string ConfirmToken = "DELETE-QA-TEST-DATA";
    private readonly IAppDbContext _db;
    public MaintenanceController(IAppDbContext db) => _db = db;

    [HttpPost("purge-qa-data")]
    public async Task<ActionResult> Purge([FromQuery] string confirm, CancellationToken ct)
    {
        if (!string.Equals(confirm, ConfirmToken, StringComparison.Ordinal))
            return BadRequest(new { error = "confirm token required" });

        var sales = await _db.Sales
            .Include(s => s.Items)
            .Where(s => !s.IsDeleted && s.Notes != null && s.Notes.StartsWith("QA"))
            .ToListAsync(ct);

        var restoredStock = 0;
        var adjustedCustomers = 0;

        foreach (var sale in sales)
        {
            foreach (var item in sale.Items)
            {
                var product = await _db.Products.FirstOrDefaultAsync(p => p.Id == item.ProductId, ct);
                if (product == null || !product.TrackStock) continue;

                var before = product.StockQty;
                product.StockQty += item.Quantity;
                _db.InventoryMovements.Add(new InventoryMovement
                {
                    ProductId = product.Id,
                    Type = MovementType.Adjustment,
                    Quantity = item.Quantity,
                    QuantityBefore = before,
                    QuantityAfter = product.StockQty,
                    UnitCost = product.CostPrice,
                    Reference = sale.InvoiceNumber,
                    Reason = "إلغاء فاتورة تيست",
                    UserId = sale.CashierId
                });
                restoredStock++;
            }

            if (sale.CustomerId.HasValue && sale.DueAmount > 0)
            {
                var customer = await _db.Customers.FirstOrDefaultAsync(c => c.Id == sale.CustomerId, ct);
                if (customer != null)
                {
                    customer.CreditBalance = Math.Max(0m, Math.Round(customer.CreditBalance - sale.DueAmount, 2));
                    adjustedCustomers++;
                }
            }

            sale.IsDeleted = true;
        }

        var qaProduct = await _db.Products.FirstOrDefaultAsync(p => p.Sku == "QA-TEST-01", ct);
        if (qaProduct != null) qaProduct.IsDeleted = true;

        await _db.SaveChangesAsync(ct);

        return Ok(new
        {
            purgedInvoices = sales.Count,
            restoredStockLines = restoredStock,
            adjustedCustomers,
            qaProductDeleted = qaProduct != null
        });
    }
}
