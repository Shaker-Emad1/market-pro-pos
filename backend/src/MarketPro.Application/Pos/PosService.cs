using MarketPro.Application.Common;
using MarketPro.Application.Common.Interfaces;
using MarketPro.Application.Common.Settings;
using MarketPro.Application.Pos.Dtos;
using MarketPro.Domain.Entities;
using MarketPro.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace MarketPro.Application.Pos;

public interface IPosService
{
    Task<List<PosCategoryDto>> GetCategoriesAsync(CancellationToken ct);
    Task<List<PosProductDto>> SearchProductsAsync(string? query, Guid? categoryId, CancellationToken ct);
    Task<PosProductDto?> GetByBarcodeAsync(string barcode, CancellationToken ct);
    Task<Result<SaleSummaryDto>> CreateSaleAsync(CreateSaleRequest req, Guid cashierId, CancellationToken ct);
    Task<PagedResult<SaleListDto>> GetSalesAsync(SaleQuery query, CancellationToken ct);
    Task<SaleDetailDto?> GetSaleAsync(Guid id, CancellationToken ct);
    Task<Result<SaleReturnResultDto>> ReturnAsync(Guid saleId, CreateReturnRequest req, Guid userId, CancellationToken ct);
    Task<Result<SaleReturnResultDto>> CancelSaleAsync(Guid saleId, string? reason, Guid userId, CancellationToken ct);
}

public class PosService : IPosService
{
    private readonly IAppDbContext _db;
    private readonly StoreSettings _store;

    /// <summary>Serialises invoice-number allocation so two cashiers cannot pick the same number.</summary>
    private static readonly SemaphoreSlim InvoiceLock = new(1, 1);

    public PosService(IAppDbContext db, IOptions<StoreSettings> store)
    {
        _db = db;
        _store = store.Value;
    }

    private static decimal R(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

    public async Task<List<PosCategoryDto>> GetCategoriesAsync(CancellationToken ct)
    {
        return await _db.Categories
            .Where(c => !c.IsDeleted)
            .OrderBy(c => c.DisplayOrder).ThenBy(c => c.NameAr)
            .Select(c => new PosCategoryDto(
                c.Id, c.NameAr, c.IconName, c.ColorHex,
                c.Products.Count(p => !p.IsDeleted && p.IsActive)))
            .ToListAsync(ct);
    }

    public async Task<List<PosProductDto>> SearchProductsAsync(string? query, Guid? categoryId, CancellationToken ct)
    {
        var q = _db.Products
            .Where(p => !p.IsDeleted && p.IsActive);

        if (categoryId.HasValue)
            q = q.Where(p => p.CategoryId == categoryId.Value);

        if (!string.IsNullOrWhiteSpace(query))
        {
            var s = query.Trim();
            q = q.Where(p =>
                p.NameAr.Contains(s) ||
                (p.NameEn != null && p.NameEn.Contains(s)) ||
                p.Sku.Contains(s) ||
                (p.Barcode != null && p.Barcode.Contains(s)));
        }

        return await q
            .OrderBy(p => p.NameAr)
            .Take(60)
            .Select(p => new PosProductDto(
                p.Id, p.Sku, p.Barcode, p.NameAr, p.NameEn,
                p.SellPrice, p.DiscountPrice, p.TaxRate, p.StockQty, p.Unit,
                p.ImageUrl, p.CategoryId, p.Category!.NameAr))
            .ToListAsync(ct);
    }

    public async Task<PosProductDto?> GetByBarcodeAsync(string barcode, CancellationToken ct)
    {
        return await _db.Products
            .Where(p => !p.IsDeleted && p.IsActive && p.Barcode == barcode)
            .Select(p => new PosProductDto(
                p.Id, p.Sku, p.Barcode, p.NameAr, p.NameEn,
                p.SellPrice, p.DiscountPrice, p.TaxRate, p.StockQty, p.Unit,
                p.ImageUrl, p.CategoryId, p.Category!.NameAr))
            .FirstOrDefaultAsync(ct);
    }

    // ------------------------------------------------------------------ sale

    public async Task<Result<SaleSummaryDto>> CreateSaleAsync(CreateSaleRequest req, Guid cashierId, CancellationToken ct)
    {
        if (req.Items == null || req.Items.Count == 0)
            return Result<SaleSummaryDto>.Fail("الفاتورة فارغة");

        // Idempotency: a double click or a retried POST with the same key returns
        // the invoice that was already created instead of charging twice.
        if (!string.IsNullOrWhiteSpace(req.ClientRequestId))
        {
            var existing = await _db.Sales
                .Include(s => s.Items)
                .Include(s => s.Payments)
                .FirstOrDefaultAsync(s => s.ClientRequestId == req.ClientRequestId, ct);
            if (existing != null)
                return Result<SaleSummaryDto>.Ok(await BuildSummaryAsync(existing, ct));
        }

        if (req.DiscountAmount < 0)
            return Result<SaleSummaryDto>.Fail("الخصم على الفاتورة لا يمكن أن يكون سالباً");

        var productIds = req.Items.Select(i => i.ProductId).Distinct().ToList();
        var products = await _db.Products
            .Where(p => productIds.Contains(p.Id) && !p.IsDeleted)
            .ToDictionaryAsync(p => p.Id, ct);

        if (products.Count != productIds.Count)
            return Result<SaleSummaryDto>.Fail("بعض المنتجات غير موجودة");

        var sale = new Sale
        {
            InvoiceNumber = string.Empty,
            SaleDate = DateTime.UtcNow,
            CustomerId = req.CustomerId,
            CashierId = cashierId,
            PaymentMethod = req.PaymentMethod,
            Notes = req.Notes,
            DiscountAmount = R(req.DiscountAmount),
            ClientRequestId = string.IsNullOrWhiteSpace(req.ClientRequestId) ? null : req.ClientRequestId
        };

        decimal subTotal = 0m;
        decimal taxTotal = 0m;

        foreach (var item in req.Items)
        {
            var p = products[item.ProductId];

            if (item.Quantity <= 0)
                return Result<SaleSummaryDto>.Fail($"الكمية يجب أن تكون أكبر من صفر: {p.NameAr}");

            if (item.LineDiscount < 0)
                return Result<SaleSummaryDto>.Fail($"الخصم على الصنف لا يمكن أن يكون سالباً: {p.NameAr}");

            if (item.OverrideUnitPrice.HasValue && item.OverrideUnitPrice.Value < 0)
                return Result<SaleSummaryDto>.Fail($"سعر الوحدة لا يمكن أن يكون سالباً: {p.NameAr}");

            if (p.TrackStock && p.StockQty < item.Quantity)
                return Result<SaleSummaryDto>.Fail($"رصيد غير كاف للمنتج: {p.NameAr}");

            var unitPrice = R(item.OverrideUnitPrice ?? (p.DiscountPrice ?? p.SellPrice));
            var lineGross = R(unitPrice * item.Quantity - item.LineDiscount);

            if (lineGross < 0)
                return Result<SaleSummaryDto>.Fail($"الخصم على الصنف أكبر من قيمته: {p.NameAr}");

            var lineTax = R(lineGross * (p.TaxRate / 100m));
            var lineTotal = R(lineGross + lineTax);

            sale.Items.Add(new SaleItem
            {
                ProductId = p.Id,
                ProductNameSnapshot = p.NameAr,
                Quantity = item.Quantity,
                UnitPrice = unitPrice,
                DiscountAmount = R(item.LineDiscount),
                TaxRate = p.TaxRate,
                LineTotal = lineTotal
            });

            subTotal += lineGross;
            taxTotal += lineTax;

            if (p.TrackStock)
            {
                var before = p.StockQty;
                p.StockQty -= item.Quantity;
                _db.InventoryMovements.Add(new InventoryMovement
                {
                    ProductId = p.Id,
                    Type = MovementType.Sale,
                    Quantity = -item.Quantity,
                    QuantityBefore = before,
                    QuantityAfter = p.StockQty,
                    UnitCost = p.CostPrice,
                    Reference = "(pending)",
                    UserId = cashierId
                });
            }
        }

        subTotal = R(subTotal);
        taxTotal = R(taxTotal);
        var gross = R(subTotal + taxTotal);

        if (sale.DiscountAmount > gross)
            return Result<SaleSummaryDto>.Fail($"الخصم ({sale.DiscountAmount}) أكبر من إجمالي الفاتورة ({gross})");

        var total = R(gross - sale.DiscountAmount);

        // ---- tenders -------------------------------------------------------
        var tenders = new List<SalePayment>();
        if (req.Payments is { Count: > 0 })
        {
            foreach (var t in req.Payments)
            {
                if (t.Amount < 0)
                    return Result<SaleSummaryDto>.Fail("مبلغ الدفع لا يمكن أن يكون سالباً");
                if (t.Method is PaymentMethod.Credit)
                    return Result<SaleSummaryDto>.Fail("الدفع الآجل لا يُسجَّل كسطر دفع، اختر طريقة الدفع الآجل للفاتورة");
                tenders.Add(new SalePayment { Method = t.Method, Amount = R(t.Amount) });
            }
        }
        else
        {
            if (req.PaidAmount < 0)
                return Result<SaleSummaryDto>.Fail("المبلغ المدفوع لا يمكن أن يكون سالباً");
            tenders.Add(new SalePayment { Method = req.PaymentMethod, Amount = R(req.PaidAmount) });
        }

        var paidTotal = R(tenders.Sum(t => t.Amount));
        var cashPaid = R(tenders.Where(t => t.Method == PaymentMethod.Cash).Sum(t => t.Amount));
        var cardPaid = R(tenders.Where(t => t.Method == PaymentMethod.Card).Sum(t => t.Amount));

        if (req.PaymentMethod == PaymentMethod.Credit)
        {
            if (!req.CustomerId.HasValue)
                return Result<SaleSummaryDto>.Fail("البيع الآجل يحتاج عميلاً مسجلاً");

            if (paidTotal > total)
                return Result<SaleSummaryDto>.Fail("المبلغ المدفوع أكبر من إجمالي الفاتورة");
        }
        else
        {
            if (paidTotal < total)
                return Result<SaleSummaryDto>.Fail($"المبلغ المدفوع ({paidTotal}) أقل من إجمالي الفاتورة ({total})");

            if (cardPaid > total)
                return Result<SaleSummaryDto>.Fail("المبلغ المدفوع بالكارت أكبر من إجمالي الفاتورة");
        }

        var change = R(Math.Max(0m, paidTotal - total));

        if (req.PaymentMethod == PaymentMethod.Mixed && (cashPaid <= 0 || cardPaid <= 0))
            return Result<SaleSummaryDto>.Fail("الدفع المقسوم يحتاج مبلغاً نقدياً ومبلغاً بالكارت");

        sale.SubTotal = subTotal;
        sale.TaxAmount = taxTotal;
        sale.Total = total;
        sale.PaidAmount = paidTotal;
        sale.ChangeAmount = change;
        sale.DueAmount = R(Math.Max(0m, total - paidTotal));

        foreach (var t in tenders) sale.Payments.Add(t);

        // Credit sale: what was not paid now becomes the customer's debt.
        if (sale.DueAmount > 0)
        {
            var customer = await _db.Customers.FirstOrDefaultAsync(c => c.Id == req.CustomerId, ct);
            if (customer == null)
                return Result<SaleSummaryDto>.Fail("العميل غير موجود");
            customer.CreditBalance = R(customer.CreditBalance + sale.DueAmount);
            customer.LoyaltyPoints += Math.Floor(total * 0.1m);
        }
        else if (req.CustomerId.HasValue)
        {
            var customer = await _db.Customers.FirstOrDefaultAsync(c => c.Id == req.CustomerId, ct);
            if (customer != null) customer.LoyaltyPoints += Math.Floor(total * 0.1m);
        }

        _db.Sales.Add(sale);

        // Allocate the invoice number and save under a process-wide lock, retrying
        // if another writer took the same number between the read and the insert.
        await InvoiceLock.WaitAsync(ct);
        try
        {
            for (var attempt = 1; attempt <= 5; attempt++)
            {
                sale.InvoiceNumber = await GenerateInvoiceNumberAsync("INV", ct);

                foreach (var m in _db.InventoryMovements.Local.Where(m => m.Reference == "(pending)"))
                    m.Reference = sale.InvoiceNumber;

                try
                {
                    await _db.SaveChangesAsync(ct);
                    break;
                }
                catch (DbUpdateException) when (attempt < 5)
                {
                    foreach (var m in sale.Items.ToList()) _db.Detach(m);
                    foreach (var p in sale.Payments.ToList()) _db.Detach(p);
                    sale.Items.Clear();
                    sale.Payments.Clear();
                    await Task.Delay(20 * attempt, ct);
                }
            }
        }
        finally
        {
            InvoiceLock.Release();
        }

        var saved = await _db.Sales
            .Include(s => s.Items)
            .Include(s => s.Payments)
            .FirstOrDefaultAsync(s => s.Id == sale.Id, ct) ?? sale;

        return Result<SaleSummaryDto>.Ok(await BuildSummaryAsync(saved, ct));
    }

    public async Task<PagedResult<SaleListDto>> GetSalesAsync(SaleQuery query, CancellationToken ct)
    {
        var from = StoreClock.ToUtcBoundary(query.From ?? DateTime.UtcNow.Date.AddDays(-7), _store.TimeZone);
        var to = StoreClock.ToUtcBoundary(query.To ?? DateTime.UtcNow.Date.AddDays(1), _store.TimeZone);

        var q = _db.Sales
            .Include(s => s.Customer)
            .Include(s => s.Payments)
            .Where(s => !s.IsDeleted && s.SaleDate >= from && s.SaleDate <= to);

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var s = query.Search.Trim();
            q = q.Where(x => x.InvoiceNumber.Contains(s) ||
                             (x.Customer != null && x.Customer.FullName.Contains(s)));
        }

        if (query.CancelledOnly == true) q = q.Where(x => x.IsCancelled);
        if (query.CancelledOnly == false) q = q.Where(x => !x.IsCancelled);

        var total = await q.CountAsync(ct);
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, 200);

        var rows = await q
            .OrderByDescending(s => s.SaleDate)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var items = rows.Select(s =>
        {
            var paid = TendersPaid(s);
            return new SaleListDto(
                s.Id, s.InvoiceNumber, s.SaleDate, s.SubTotal, s.DiscountAmount, s.TaxAmount,
                s.Total, paid, s.ChangeAmount, DueOf(s, paid), s.ReturnedAmount,
                s.IsCancelled, s.PaymentMethod, s.Customer?.FullName,
                s.Payments.Select(p => new PaymentSplitDto(p.Method, p.Amount)).ToList());
        }).ToList();

        return new PagedResult<SaleListDto>
        {
            Items = items, TotalCount = total, Page = page, PageSize = pageSize
        };
    }

    public async Task<SaleDetailDto?> GetSaleAsync(Guid id, CancellationToken ct)
    {
        var sale = await _db.Sales
            .Include(s => s.Items)
            .Include(s => s.Payments)
            .Include(s => s.Customer)
            .Include(s => s.Returns).ThenInclude(r => r.Items)
            .FirstOrDefaultAsync(s => s.Id == id, ct);

        if (sale == null) return null;

        var cashier = await _db.Users.Where(u => u.Id == sale.CashierId).Select(u => u.FullName).FirstOrDefaultAsync(ct) ?? "—";

        return new SaleDetailDto(
            sale.Id, sale.InvoiceNumber, sale.SaleDate,
            sale.SubTotal, sale.DiscountAmount, sale.TaxAmount, sale.Total,
            TendersPaid(sale), sale.ChangeAmount, DueOf(sale, TendersPaid(sale)), sale.ReturnedAmount,
            sale.IsCancelled, sale.CancelledAt, sale.PaymentMethod, cashier,
            sale.Customer?.FullName, sale.Notes,
            sale.Items.Select(i => new SaleLineDetailDto(
                i.Id, i.ProductId, i.ProductNameSnapshot, i.Quantity, i.UnitPrice,
                i.DiscountAmount, i.TaxRate, i.LineTotal,
                sale.Returns.SelectMany(r => r.Items).Where(ri => ri.SaleItemId == i.Id).Sum(ri => ri.Quantity)
            )).ToList(),
            sale.Payments.Select(p => new PaymentSplitDto(p.Method, p.Amount)).ToList(),
            sale.Returns.Select(r => new SaleReturnDto(
                r.Id, r.ReturnNumber, r.ReturnedAt, r.RefundAmount, r.Reason, r.IsFullCancel,
                r.Items.Select(i => new SaleReturnLineDto(i.SaleItemId, i.ProductNameSnapshot, i.Quantity, i.RefundAmount)).ToList()
            )).ToList()
        );
    }

    // ---------------------------------------------------------------- returns

    public async Task<Result<SaleReturnResultDto>> ReturnAsync(Guid saleId, CreateReturnRequest req, Guid userId, CancellationToken ct)
    {
        var sale = await _db.Sales
            .Include(s => s.Items)
            .Include(s => s.Returns).ThenInclude(r => r.Items)
            .FirstOrDefaultAsync(s => s.Id == saleId, ct);

        if (sale == null) return Result<SaleReturnResultDto>.Fail("الفاتورة غير موجودة");
        if (sale.IsCancelled) return Result<SaleReturnResultDto>.Fail("الفاتورة ملغاة بالفعل");
        if (req.Items == null || req.Items.Count == 0)
            return Result<SaleReturnResultDto>.Fail("اختر صنفاً واحداً على الأقل للاسترجاع");

        var returnedByItem = sale.Returns
            .SelectMany(r => r.Items)
            .GroupBy(i => i.SaleItemId)
            .ToDictionary(g => g.Key, g => g.Sum(i => i.Quantity));

        var ret = new SaleReturn
        {
            SaleId = sale.Id,
            ReturnedAt = DateTime.UtcNow,
            Reason = req.Reason,
            UserId = userId,
            IsFullCancel = false
        };

        decimal refund = 0m;

        foreach (var line in req.Items)
        {
            var item = sale.Items.FirstOrDefault(i => i.Id == line.SaleItemId);
            if (item == null)
                return Result<SaleReturnResultDto>.Fail("صنف غير موجود في هذه الفاتورة");

            if (line.Quantity <= 0)
                return Result<SaleReturnResultDto>.Fail($"كمية الاسترجاع يجب أن تكون أكبر من صفر: {item.ProductNameSnapshot}");

            var already = returnedByItem.TryGetValue(item.Id, out var a) ? a : 0m;
            var available = item.Quantity - already;

            if (line.Quantity > available)
                return Result<SaleReturnResultDto>.Fail(
                    $"لا يمكن استرجاع {line.Quantity} من {item.ProductNameSnapshot} — المتاح للاسترجاع {available}");

            var unitRefund = item.Quantity == 0 ? 0m : item.LineTotal / item.Quantity;
            var lineRefund = R(unitRefund * line.Quantity);

            ret.Items.Add(new SaleReturnItem
            {
                SaleItemId = item.Id,
                ProductId = item.ProductId,
                ProductNameSnapshot = item.ProductNameSnapshot,
                Quantity = line.Quantity,
                UnitPrice = item.UnitPrice,
                RefundAmount = lineRefund
            });

            refund += lineRefund;

            var product = await _db.Products.FirstOrDefaultAsync(p => p.Id == item.ProductId, ct);
            if (product != null && product.TrackStock)
            {
                var before = product.StockQty;
                product.StockQty += line.Quantity;
                _db.InventoryMovements.Add(new InventoryMovement
                {
                    ProductId = product.Id,
                    Type = MovementType.Return,
                    Quantity = line.Quantity,
                    QuantityBefore = before,
                    QuantityAfter = product.StockQty,
                    UnitCost = product.CostPrice,
                    Reference = "(return)",
                    Reason = req.Reason ?? "مرتجع مبيعات",
                    UserId = userId
                });
            }
        }

        refund = R(refund);

        // A credit invoice still unpaid is settled by the return before any cash leaves the drawer.
        var debtOffset = 0m;
        if (sale.DueAmount > 0)
        {
            debtOffset = Math.Min(sale.DueAmount, refund);
            sale.DueAmount = R(sale.DueAmount - debtOffset);

            if (sale.CustomerId.HasValue)
            {
                var customer = await _db.Customers.FirstOrDefaultAsync(c => c.Id == sale.CustomerId, ct);
                if (customer != null)
                    customer.CreditBalance = R(Math.Max(0m, customer.CreditBalance - debtOffset));
            }
        }

        var cashRefund = R(refund - debtOffset);

        ret.RefundAmount = cashRefund;
        sale.ReturnedAmount = R(sale.ReturnedAmount + refund);

        _db.SaleReturns.Add(ret);
        await _db.SaveChangesAsync(ct);

        // Fill the return number now that the row exists.
        ret.ReturnNumber = $"RET-{StoreClock.LocalNow(_store.TimeZone):yyyyMMdd}-{ret.Id.ToString()[..4].ToUpperInvariant()}";
        foreach (var m in _db.InventoryMovements.Local.Where(m => m.Reference == "(return)"))
            m.Reference = ret.ReturnNumber;
        await _db.SaveChangesAsync(ct);

        return Result<SaleReturnResultDto>.Ok(new SaleReturnResultDto(
            ret.Id, ret.ReturnNumber, ret.ReturnedAt, refund, cashRefund, debtOffset,
            sale.Id, sale.InvoiceNumber, sale.ReturnedAmount, sale.DueAmount, sale.IsCancelled,
            ret.Items.Select(i => new SaleReturnLineDto(i.SaleItemId, i.ProductNameSnapshot, i.Quantity, i.RefundAmount)).ToList()
        ));
    }

    public async Task<Result<SaleReturnResultDto>> CancelSaleAsync(Guid saleId, string? reason, Guid userId, CancellationToken ct)
    {
        var sale = await _db.Sales
            .Include(s => s.Items)
            .Include(s => s.Returns).ThenInclude(r => r.Items)
            .FirstOrDefaultAsync(s => s.Id == saleId, ct);

        if (sale == null) return Result<SaleReturnResultDto>.Fail("الفاتورة غير موجودة");
        if (sale.IsCancelled) return Result<SaleReturnResultDto>.Fail("الفاتورة ملغاة بالفعل");

        var returnedByItem = sale.Returns
            .SelectMany(r => r.Items)
            .GroupBy(i => i.SaleItemId)
            .ToDictionary(g => g.Key, g => g.Sum(i => i.Quantity));

        var remaining = sale.Items
            .Select(i => new ReturnLineDto(i.Id, i.Quantity - (returnedByItem.TryGetValue(i.Id, out var q) ? q : 0m)))
            .Where(l => l.Quantity > 0)
            .ToList();

        if (remaining.Count > 0)
        {
            var res = await ReturnAsync(saleId, new CreateReturnRequest(remaining, reason ?? "إلغاء فاتورة"), userId, ct);
            if (!res.Success) return res;
        }

        var fresh = await _db.Sales.FirstAsync(s => s.Id == saleId, ct);
        fresh.IsCancelled = true;
        fresh.CancelledAt = DateTime.UtcNow;
        fresh.Notes = string.IsNullOrWhiteSpace(fresh.Notes) ? reason : $"{fresh.Notes} | {reason}";
        await _db.SaveChangesAsync(ct);

        var lastReturn = await _db.SaleReturns
            .Include(r => r.Items)
            .Where(r => r.SaleId == saleId)
            .OrderByDescending(r => r.ReturnedAt)
            .FirstOrDefaultAsync(ct);

        return Result<SaleReturnResultDto>.Ok(new SaleReturnResultDto(
            lastReturn?.Id ?? Guid.Empty,
            lastReturn?.ReturnNumber ?? "—",
            lastReturn?.ReturnedAt ?? DateTime.UtcNow,
            fresh.ReturnedAmount, lastReturn?.RefundAmount ?? 0m, 0m,
            fresh.Id, fresh.InvoiceNumber, fresh.ReturnedAmount, fresh.DueAmount, true,
            lastReturn?.Items.Select(i => new SaleReturnLineDto(i.SaleItemId, i.ProductNameSnapshot, i.Quantity, i.RefundAmount)).ToList()
                ?? new List<SaleReturnLineDto>()
        ));
    }

    // ---------------------------------------------------------------- helpers

    // المدفوع مصدره جدول الدفعات نفسه، مش عمود مخزّن ممكن يفضل صفر
    // على فواتير مدفوعة (باج الأوديت: 21 فاتورة "مدفوعة" ومكتوب عليها 0.00).
    private static decimal TendersPaid(Sale s)
    {
        var tenders = s.Payments.Sum(p => p.Amount);
        // فواتير قديمة اتزرعت قبل ما صفوف الدفعات تتكتب: نرجع للعمود المخزّن بدل ما نطبع 0.00
        return tenders > 0 ? tenders : s.PaidAmount;
    }

    private static decimal DueOf(Sale s, decimal paid)
        => Math.Max(0m, Math.Round(s.Total - s.ReturnedAmount - paid, 2));

    private async Task<SaleSummaryDto> BuildSummaryAsync(Sale sale, CancellationToken ct)
    {
        var cashier = await _db.Users.Where(u => u.Id == sale.CashierId).Select(u => u.FullName).FirstOrDefaultAsync(ct) ?? "—";
        var customerName = sale.CustomerId.HasValue
            ? await _db.Customers.Where(c => c.Id == sale.CustomerId).Select(c => c.FullName).FirstOrDefaultAsync(ct)
            : null;

        var units = await _db.Products
            .Where(p => sale.Items.Select(i => i.ProductId).Contains(p.Id))
            .Select(p => new { p.Id, p.Unit })
            .ToListAsync(ct);
        var unitMap = units.ToDictionary(u => u.Id, u => u.Unit);

        return new SaleSummaryDto(
            sale.Id, sale.InvoiceNumber, sale.SaleDate,
            sale.SubTotal, sale.DiscountAmount, sale.TaxAmount, sale.Total,
            TendersPaid(sale), sale.ChangeAmount, sale.PaymentMethod,
            cashier, customerName,
            sale.Items.Select(i => new SaleLineDto(
                i.ProductNameSnapshot, i.Quantity, i.UnitPrice,
                i.DiscountAmount, i.TaxRate, i.LineTotal,
                unitMap.TryGetValue(i.ProductId, out var u) ? u : UnitType.Piece)).ToList(),
            ReceiptQrPayload(sale),
            new StoreInfoDto(
                _store.NameAr, _store.NameEn, _store.AddressAr,
                _store.Phone, _store.TaxNumber, _store.Currency,
                _store.LogoUrl, _store.FooterAr, _store.FooterEn,
                _store.ReceiptWidthMm),
            sale.DueAmount,
            sale.ReturnedAmount,
            sale.IsCancelled,
            sale.Payments.Select(p => new PaymentSplitDto(p.Method, p.Amount)).ToList()
        );
    }

    // QR على الفاتورة: بيانات الفاتورة نفسها فقط (رقم، تاريخ، إجمالي، عملة).
    // مفيش أي توقيع أو رقم ضريبي مزعوم جواه.
    private string ReceiptQrPayload(Sale sale) =>
        $"INV|{sale.InvoiceNumber}|{sale.SaleDate:yyyy-MM-dd HH:mm}|{sale.Total:0.00}|{_store.Currency}";

    private async Task<string> GenerateInvoiceNumberAsync(string kind, CancellationToken ct)
    {
        var localNow = StoreClock.LocalNow(_store.TimeZone);
        var prefix = $"{kind}-{localNow:yyyyMMdd}-";

        var lastNum = await _db.Sales
            .IgnoreQueryFilters()
            .Where(s => s.InvoiceNumber.StartsWith(prefix))
            .OrderByDescending(s => s.InvoiceNumber)
            .Select(s => s.InvoiceNumber)
            .FirstOrDefaultAsync(ct);

        var seq = 1;
        if (lastNum != null)
        {
            var tail = lastNum.Substring(prefix.Length);
            if (int.TryParse(tail, out var n)) seq = n + 1;
        }
        return prefix + seq.ToString("D4");
    }
}
