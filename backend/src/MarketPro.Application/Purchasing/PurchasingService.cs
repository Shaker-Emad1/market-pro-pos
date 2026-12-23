using MarketPro.Application.Common;
using MarketPro.Application.Common.Interfaces;
using MarketPro.Application.Common.Settings;
using MarketPro.Domain.Entities;
using MarketPro.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace MarketPro.Application.Purchasing;

public interface ISupplierService
{
    Task<PagedResult<SupplierDto>> GetAsync(SupplierQuery query, CancellationToken ct);
    Task<SupplierDto?> GetByIdAsync(Guid id, CancellationToken ct);
    Task<Result<SupplierDto>> CreateAsync(CreateSupplierDto dto, CancellationToken ct);
    Task<Result<SupplierDto>> UpdateAsync(Guid id, UpdateSupplierDto dto, CancellationToken ct);
    Task<bool> DeleteAsync(Guid id, CancellationToken ct);
    Task<Result<SupplierDto>> PayAsync(Guid id, decimal amount, string? notes, CancellationToken ct);
    Task<PagedResult<SupplierPaymentHistoryDto>> GetHistoryAsync(Guid id, int page, int pageSize, CancellationToken ct);
}

public record SupplierQuery(string? Search, bool? HasBalance, int Page = 1, int PageSize = 20);

public record SupplierDto(
    Guid Id, string Name, string? Phone, string? Email, string? Notes,
    decimal Balance, int PurchaseCount, decimal TotalPurchased);

public record CreateSupplierDto(string Name, string? Phone, string? Email, string? Notes, decimal Balance = 0m);

public record UpdateSupplierDto(string Name, string? Phone, string? Email, string? Notes);

public record SupplierPaymentHistoryDto(
    Guid Id, string InvoiceNumber, DateTime InvoiceDate, decimal Total,
    decimal PaidAmount, decimal RemainingAmount);

public class SupplierService : ISupplierService
{
    private readonly IAppDbContext _db;
    public SupplierService(IAppDbContext db) => _db = db;

    private static decimal R(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

    public async Task<PagedResult<SupplierDto>> GetAsync(SupplierQuery query, CancellationToken ct)
    {
        var q = _db.Suppliers.Include(s => s.Purchases).Where(s => !s.IsDeleted);

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var s = query.Search.Trim();
            q = q.Where(x => x.Name.Contains(s) || (x.Phone != null && x.Phone.Contains(s)));
        }

        if (query.HasBalance == true) q = q.Where(x => x.Balance > 0);

        var total = await q.CountAsync(ct);
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, 200);

        var rows = await q.OrderBy(x => x.Name).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);

        var items = rows.Select(s => new SupplierDto(
            s.Id, s.Name, s.Phone, s.Email, s.Notes, s.Balance,
            s.Purchases.Count(p => !p.IsDeleted),
            s.Purchases.Where(p => !p.IsDeleted).Sum(p => p.Total)
        )).ToList();

        return new PagedResult<SupplierDto> { Items = items, TotalCount = total, Page = page, PageSize = pageSize };
    }

    public async Task<SupplierDto?> GetByIdAsync(Guid id, CancellationToken ct)
    {
        var s = await _db.Suppliers.Include(x => x.Purchases)
            .FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted, ct);
        if (s == null) return null;
        return new SupplierDto(s.Id, s.Name, s.Phone, s.Email, s.Notes, s.Balance,
            s.Purchases.Count(p => !p.IsDeleted),
            s.Purchases.Where(p => !p.IsDeleted).Sum(p => p.Total));
    }

    public async Task<Result<SupplierDto>> CreateAsync(CreateSupplierDto dto, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(dto.Name))
            return Result<SupplierDto>.Fail("اسم المورد مطلوب");
        if (dto.Balance < 0)
            return Result<SupplierDto>.Fail("الرصيد الافتتاحي لا يمكن أن يكون سالباً");

        var supplier = new Supplier
        {
            Name = dto.Name.Trim(),
            Phone = dto.Phone,
            Email = dto.Email,
            Notes = dto.Notes,
            Balance = R(dto.Balance)
        };

        _db.Suppliers.Add(supplier);
        await _db.SaveChangesAsync(ct);

        return Result<SupplierDto>.Ok(new SupplierDto(
            supplier.Id, supplier.Name, supplier.Phone, supplier.Email, supplier.Notes, supplier.Balance, 0, 0m));
    }

    public async Task<Result<SupplierDto>> UpdateAsync(Guid id, UpdateSupplierDto dto, CancellationToken ct)
    {
        var supplier = await _db.Suppliers.FirstOrDefaultAsync(s => s.Id == id && !s.IsDeleted, ct);
        if (supplier == null) return Result<SupplierDto>.Fail("المورد غير موجود");
        if (string.IsNullOrWhiteSpace(dto.Name)) return Result<SupplierDto>.Fail("اسم المورد مطلوب");

        supplier.Name = dto.Name.Trim();
        supplier.Phone = dto.Phone;
        supplier.Email = dto.Email;
        supplier.Notes = dto.Notes;
        await _db.SaveChangesAsync(ct);

        return Result<SupplierDto>.Ok(new SupplierDto(
            supplier.Id, supplier.Name, supplier.Phone, supplier.Email, supplier.Notes, supplier.Balance, 0, 0m));
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken ct)
    {
        var supplier = await _db.Suppliers.FirstOrDefaultAsync(s => s.Id == id && !s.IsDeleted, ct);
        if (supplier == null) return false;

        var hasPurchases = await _db.PurchaseInvoices.AnyAsync(p => p.SupplierId == id && !p.IsDeleted, ct);
        if (hasPurchases) return false;

        supplier.IsDeleted = true;
        await _db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<Result<SupplierDto>> PayAsync(Guid id, decimal amount, string? notes, CancellationToken ct)
    {
        var supplier = await _db.Suppliers.Include(s => s.Purchases)
            .FirstOrDefaultAsync(s => s.Id == id && !s.IsDeleted, ct);
        if (supplier == null) return Result<SupplierDto>.Fail("المورد غير موجود");

        if (amount <= 0) return Result<SupplierDto>.Fail("المبلغ المدفوع يجب أن يكون أكبر من الصفر");
        if (amount > supplier.Balance)
            return Result<SupplierDto>.Fail($"المبلغ ({amount}) أكبر من رصيد المورد المستحق ({supplier.Balance})");

        supplier.Balance = R(supplier.Balance - amount);

        // Settle the oldest unpaid purchase invoices first, so the aging stays truthful.
        var open = supplier.Purchases
            .Where(p => !p.IsDeleted && p.RemainingAmount > 0)
            .OrderBy(p => p.InvoiceDate)
            .ToList();

        var left = amount;
        foreach (var inv in open)
        {
            if (left <= 0) break;
            var take = Math.Min(inv.RemainingAmount, left);
            inv.RemainingAmount = R(inv.RemainingAmount - take);
            inv.PaidAmount = R(inv.PaidAmount + take);
            left = R(left - take);
        }

        if (!string.IsNullOrWhiteSpace(notes))
            supplier.Notes = $"{supplier.Notes}\n[{DateTime.UtcNow:yyyy/MM/dd}]: سداد {amount} - {notes}".Trim();

        await _db.SaveChangesAsync(ct);

        return Result<SupplierDto>.Ok(new SupplierDto(
            supplier.Id, supplier.Name, supplier.Phone, supplier.Email, supplier.Notes, supplier.Balance,
            supplier.Purchases.Count(p => !p.IsDeleted),
            supplier.Purchases.Where(p => !p.IsDeleted).Sum(p => p.Total)));
    }

    public async Task<PagedResult<SupplierPaymentHistoryDto>> GetHistoryAsync(Guid id, int page, int pageSize, CancellationToken ct)
    {
        var q = _db.PurchaseInvoices.Where(p => p.SupplierId == id && !p.IsDeleted);
        var total = await q.CountAsync(ct);
        var p1 = Math.Max(1, page);
        var ps = Math.Clamp(pageSize, 1, 200);

        var items = await q.OrderByDescending(p => p.InvoiceDate)
            .Skip((p1 - 1) * ps).Take(ps)
            .Select(p => new SupplierPaymentHistoryDto(
                p.Id, p.InvoiceNumber, p.InvoiceDate, p.Total, p.PaidAmount, p.RemainingAmount))
            .ToListAsync(ct);

        return new PagedResult<SupplierPaymentHistoryDto> { Items = items, TotalCount = total, Page = p1, PageSize = ps };
    }
}

// --------------------------------------------------------------- purchases

public interface IPurchaseService
{
    Task<PagedResult<PurchaseListDto>> GetAsync(PurchaseQuery query, CancellationToken ct);
    Task<PurchaseDetailDto?> GetByIdAsync(Guid id, CancellationToken ct);
    Task<Result<PurchaseDetailDto>> CreateAsync(CreatePurchaseRequest req, Guid userId, CancellationToken ct);
}

public record PurchaseQuery(DateTime? From, DateTime? To, Guid? SupplierId, int Page = 1, int PageSize = 20);

public record PurchaseListDto(
    Guid Id, string InvoiceNumber, DateTime InvoiceDate, string SupplierName,
    decimal SubTotal, decimal DiscountAmount, decimal Total, decimal PaidAmount,
    decimal RemainingAmount, int ItemCount);

public record PurchaseLineDto(Guid ProductId, string ProductName, decimal Quantity, decimal UnitCost, decimal LineTotal);

public record PurchaseDetailDto(
    Guid Id, string InvoiceNumber, DateTime InvoiceDate, Guid SupplierId, string SupplierName,
    string? SupplierReference, string? Notes, decimal SubTotal, decimal DiscountAmount,
    decimal Total, decimal PaidAmount, decimal RemainingAmount, List<PurchaseLineDto> Items);

public record CreatePurchaseLineDto(Guid ProductId, decimal Quantity, decimal UnitCost);

public record CreatePurchaseRequest(
    Guid SupplierId,
    string? SupplierReference,
    decimal DiscountAmount,
    decimal PaidAmount,
    string? Notes,
    List<CreatePurchaseLineDto> Items
);

public class PurchaseService : IPurchaseService
{
    private readonly IAppDbContext _db;
    private readonly StoreSettings _store;
    private static readonly SemaphoreSlim Lock = new(1, 1);

    public PurchaseService(IAppDbContext db, IOptions<StoreSettings> store)
    {
        _db = db;
        _store = store.Value;
    }

    private static decimal R(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

    public async Task<PagedResult<PurchaseListDto>> GetAsync(PurchaseQuery query, CancellationToken ct)
    {
        var q = _db.PurchaseInvoices.Include(p => p.Supplier).Include(p => p.Items)
            .Where(p => !p.IsDeleted);

        if (query.From.HasValue)
        {
            var from = StoreClock.ToUtcBoundary(query.From.Value, _store.TimeZone);
            q = q.Where(p => p.InvoiceDate >= from);
        }
        if (query.To.HasValue)
        {
            var to = StoreClock.ToUtcBoundary(query.To.Value, _store.TimeZone);
            q = q.Where(p => p.InvoiceDate <= to);
        }
        if (query.SupplierId.HasValue) q = q.Where(p => p.SupplierId == query.SupplierId.Value);

        var total = await q.CountAsync(ct);
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, 200);

        var rows = await q.OrderByDescending(p => p.InvoiceDate)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);

        var items = rows.Select(p => new PurchaseListDto(
            p.Id, p.InvoiceNumber, p.InvoiceDate, p.Supplier?.Name ?? "—",
            p.SubTotal, p.DiscountAmount, p.Total, p.PaidAmount, p.RemainingAmount,
            p.Items.Count(i => !i.IsDeleted)
        )).ToList();

        return new PagedResult<PurchaseListDto> { Items = items, TotalCount = total, Page = page, PageSize = pageSize };
    }

    public async Task<PurchaseDetailDto?> GetByIdAsync(Guid id, CancellationToken ct)
    {
        var p = await _db.PurchaseInvoices.Include(x => x.Supplier).Include(x => x.Items)
            .FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted, ct);
        if (p == null) return null;

        return new PurchaseDetailDto(
            p.Id, p.InvoiceNumber, p.InvoiceDate, p.SupplierId, p.Supplier?.Name ?? "—",
            p.SupplierReference, p.Notes, p.SubTotal, p.DiscountAmount, p.Total,
            p.PaidAmount, p.RemainingAmount,
            p.Items.Where(i => !i.IsDeleted).Select(i => new PurchaseLineDto(
                i.ProductId, i.ProductNameSnapshot, i.Quantity, i.UnitCost, i.LineTotal)).ToList());
    }

    public async Task<Result<PurchaseDetailDto>> CreateAsync(CreatePurchaseRequest req, Guid userId, CancellationToken ct)
    {
        if (req.Items == null || req.Items.Count == 0)
            return Result<PurchaseDetailDto>.Fail("فاتورة الشراء فارغة");

        if (req.DiscountAmount < 0)
            return Result<PurchaseDetailDto>.Fail("الخصم لا يمكن أن يكون سالباً");

        if (req.PaidAmount < 0)
            return Result<PurchaseDetailDto>.Fail("المبلغ المدفوع لا يمكن أن يكون سالباً");

        var supplier = await _db.Suppliers.FirstOrDefaultAsync(s => s.Id == req.SupplierId && !s.IsDeleted, ct);
        if (supplier == null)
            return Result<PurchaseDetailDto>.Fail("المورد غير موجود");

        var ids = req.Items.Select(i => i.ProductId).Distinct().ToList();
        var products = await _db.Products.Where(p => ids.Contains(p.Id) && !p.IsDeleted).ToDictionaryAsync(p => p.Id, ct);
        if (products.Count != ids.Count)
            return Result<PurchaseDetailDto>.Fail("بعض المنتجات غير موجودة");

        var invoice = new PurchaseInvoice
        {
            InvoiceNumber = string.Empty,
            SupplierId = supplier.Id,
            InvoiceDate = DateTime.UtcNow,
            SupplierReference = req.SupplierReference,
            Notes = req.Notes,
            UserId = userId
        };

        decimal subTotal = 0m;

        foreach (var line in req.Items)
        {
            var p = products[line.ProductId];

            if (line.Quantity <= 0)
                return Result<PurchaseDetailDto>.Fail($"الكمية يجب أن تكون أكبر من صفر: {p.NameAr}");
            if (line.UnitCost < 0)
                return Result<PurchaseDetailDto>.Fail($"تكلفة الوحدة لا يمكن أن تكون سالبة: {p.NameAr}");

            var lineTotal = R(line.Quantity * line.UnitCost);

            invoice.Items.Add(new PurchaseItem
            {
                ProductId = p.Id,
                ProductNameSnapshot = p.NameAr,
                Quantity = line.Quantity,
                UnitCost = R(line.UnitCost),
                LineTotal = lineTotal
            });

            subTotal += lineTotal;

            // Weighted average cost: the shelf keeps a blended cost, not the last price paid.
            var before = p.StockQty;
            var newQty = before + line.Quantity;
            var oldValue = before * p.CostPrice;
            var newValue = line.Quantity * line.UnitCost;
            p.CostPrice = newQty > 0 ? R((oldValue + newValue) / newQty) : R(line.UnitCost);
            p.StockQty = newQty;

            _db.InventoryMovements.Add(new InventoryMovement
            {
                ProductId = p.Id,
                Type = MovementType.Purchase,
                Quantity = line.Quantity,
                QuantityBefore = before,
                QuantityAfter = p.StockQty,
                UnitCost = R(line.UnitCost),
                Reference = "(purchase)",
                Reason = "فاتورة شراء",
                UserId = userId
            });
        }

        subTotal = R(subTotal);

        if (req.DiscountAmount > subTotal)
            return Result<PurchaseDetailDto>.Fail($"الخصم ({req.DiscountAmount}) أكبر من إجمالي الفاتورة ({subTotal})");

        var total = R(subTotal - req.DiscountAmount);

        if (req.PaidAmount > total)
            return Result<PurchaseDetailDto>.Fail($"المبلغ المدفوع ({req.PaidAmount}) أكبر من إجمالي الفاتورة ({total})");

        invoice.SubTotal = subTotal;
        invoice.DiscountAmount = R(req.DiscountAmount);
        invoice.Total = total;
        invoice.PaidAmount = R(req.PaidAmount);
        invoice.RemainingAmount = R(total - req.PaidAmount);

        supplier.Balance = R(supplier.Balance + invoice.RemainingAmount);

        _db.PurchaseInvoices.Add(invoice);

        await Lock.WaitAsync(ct);
        try
        {
            for (var attempt = 1; attempt <= 5; attempt++)
            {
                invoice.InvoiceNumber = await NextNumberAsync(ct);
                foreach (var m in _db.InventoryMovements.Local.Where(m => m.Reference == "(purchase)"))
                    m.Reference = invoice.InvoiceNumber;
                try
                {
                    await _db.SaveChangesAsync(ct);
                    break;
                }
                catch (DbUpdateException) when (attempt < 5)
                {
                    await Task.Delay(20 * attempt, ct);
                }
            }
        }
        finally
        {
            Lock.Release();
        }

        var saved = await GetByIdAsync(invoice.Id, ct);
        return saved == null
            ? Result<PurchaseDetailDto>.Fail("تعذر حفظ الفاتورة")
            : Result<PurchaseDetailDto>.Ok(saved);
    }

    private async Task<string> NextNumberAsync(CancellationToken ct)
    {
        var prefix = $"PUR-{StoreClock.LocalNow(_store.TimeZone):yyyyMMdd}-";
        var last = await _db.PurchaseInvoices
            .IgnoreQueryFilters()
            .Where(p => p.InvoiceNumber.StartsWith(prefix))
            .OrderByDescending(p => p.InvoiceNumber)
            .Select(p => p.InvoiceNumber)
            .FirstOrDefaultAsync(ct);

        var seq = 1;
        if (last != null && int.TryParse(last.Substring(prefix.Length), out var n)) seq = n + 1;
        return prefix + seq.ToString("D4");
    }
}
