using MarketPro.Application.Common;
using MarketPro.Application.Common.Interfaces;
using MarketPro.Application.Common.Settings;
using MarketPro.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace MarketPro.Application.Reports;

public interface IReportService
{
    Task<SalesReportDto> GetSalesReportAsync(DateTime from, DateTime to, CancellationToken ct);
    Task<List<ProductSalesReportDto>> GetProductSalesReportAsync(DateTime from, DateTime to, CancellationToken ct);
    Task<List<CustomerDebtReportDto>> GetCustomerDebtReportAsync(CancellationToken ct);
    Task<InventoryStatusReportDto> GetInventoryStatusReportAsync(CancellationToken ct);
}

public record SalesReportDto(
    decimal TotalSales,
    int TotalInvoices,
    decimal TotalDiscount,
    decimal TotalTax,
    decimal NetRevenue,
    decimal AverageBasket,
    List<PaymentMethodBreakdownDto> PaymentMethods,
    List<DailyReportPointDto> DailySales,
    decimal TotalReturns = 0m,
    int ReturnCount = 0,
    decimal NetSales = 0m,
    int CancelledInvoices = 0
);

// الرقم (1=Cash, 2=Card, 3=Credit, 4=Mixed) هو اللي الواجهة بتفهمه؛
// إرسال اسم الـenum كان بيخلي كل صف يطلع "أخرى".
public record PaymentMethodBreakdownDto(int Method, int Count, decimal Total);
public record DailyReportPointDto(DateTime Date, int Count, decimal Total);

public record ProductSalesReportDto(
    string Sku,
    string ProductName,
    string CategoryName,
    decimal QuantitySold,
    decimal Revenue,
    decimal Cost,
    decimal Profit,
    decimal QuantityReturned = 0m
);

public record CustomerDebtReportDto(
    Guid CustomerId,
    string FullName,
    string? Phone,
    decimal CreditBalance,
    decimal TotalPurchased
);

public record InventoryStatusReportDto(
    int TotalItems,
    decimal TotalQuantity,
    decimal TotalCostValue,
    decimal TotalRetailValue,
    decimal ProjectedProfit,
    List<LowStockItemReportDto> LowStockItems
);

public record LowStockItemReportDto(
    string Sku,
    string NameAr,
    decimal StockQty,
    decimal MinStockQty,
    string CategoryName
);

public class ReportService : IReportService
{
    private readonly IAppDbContext _db;
    private readonly StoreSettings _store;

    public ReportService(IAppDbContext db, IOptions<StoreSettings> store)
    {
        _db = db;
        _store = store.Value;
    }

    public async Task<SalesReportDto> GetSalesReportAsync(DateTime from, DateTime to, CancellationToken ct)
    {
        // Boundaries arrive from the SPA as shop-local wall clock; the rows are UTC.
        from = StoreClock.ToUtcBoundary(from, _store.TimeZone);
        to = StoreClock.ToUtcBoundary(to, _store.TimeZone);

        // Cancelled invoices are excluded from sales; their money came back through
        // the return rows, which are reported separately.
        var salesList = await _db.Sales
            .Include(s => s.Payments)
            .Where(s => !s.IsDeleted && !s.IsCancelled && s.SaleDate >= from && s.SaleDate <= to)
            .ToListAsync(ct);

        var returns = await _db.SaleReturns
            .Where(r => !r.IsDeleted && r.ReturnedAt >= from && r.ReturnedAt <= to)
            .ToListAsync(ct);

        var cancelled = await _db.Sales
            .CountAsync(s => !s.IsDeleted && s.IsCancelled && s.SaleDate >= from && s.SaleDate <= to, ct);

        var totalSales = salesList.Sum(s => s.Total);
        var totalInvoices = salesList.Count;
        var totalDiscount = salesList.Sum(s => s.DiscountAmount);
        var totalTax = salesList.Sum(s => s.TaxAmount);
        var totalReturns = returns.Sum(r => r.RefundAmount);
        var netSales = totalSales - totalReturns;
        var netRevenue = netSales - totalTax;
        var avgBasket = totalInvoices == 0 ? 0m : Math.Round(totalSales / totalInvoices, 2);

        // How the day's money split by tender. Cash is net of the change handed back,
        // card is what the terminal took, and credit is the part the customer still owes.
        var tenderRows = new List<(PaymentMethod Method, decimal Amount)>();
        foreach (var s in salesList)
        {
            if (s.Payments.Count == 0)
            {
                tenderRows.Add((s.PaymentMethod,
                    s.PaymentMethod == PaymentMethod.Credit ? s.Total : s.PaidAmount - s.ChangeAmount));
                continue;
            }

            foreach (var p in s.Payments)
                tenderRows.Add((p.Method, p.Method == PaymentMethod.Cash ? p.Amount - s.ChangeAmount : p.Amount));

            if (s.DueAmount > 0) tenderRows.Add((PaymentMethod.Credit, s.DueAmount));
        }

        var paymentMethods = tenderRows
            .GroupBy(p => p.Method)
            .Select(g => new PaymentMethodBreakdownDto((int)g.Key, g.Count(), g.Sum(x => x.Amount)))
            .ToList();

        var dailySales = salesList
            .GroupBy(s => s.SaleDate.Date)
            .Select(g => new DailyReportPointDto(g.Key, g.Count(), g.Sum(x => x.Total)))
            .OrderBy(d => d.Date)
            .ToList();

        return new SalesReportDto(
            totalSales, totalInvoices, totalDiscount, totalTax,
            netRevenue, avgBasket, paymentMethods, dailySales,
            totalReturns, returns.Count, netSales, cancelled
        );
    }

    public async Task<List<ProductSalesReportDto>> GetProductSalesReportAsync(DateTime from, DateTime to, CancellationToken ct)
    {
        from = StoreClock.ToUtcBoundary(from, _store.TimeZone);
        to = StoreClock.ToUtcBoundary(to, _store.TimeZone);

        var items = await _db.SaleItems
            .Include(i => i.Product)
            .ThenInclude(p => p!.Category)
            .Where(i => !i.IsDeleted && !i.Sale!.IsCancelled && i.Sale!.SaleDate >= from && i.Sale!.SaleDate <= to)
            .Select(i => new
            {
                Sku = i.Product != null ? i.Product.Sku : "—",
                ProductName = i.ProductNameSnapshot,
                CategoryName = (i.Product != null && i.Product.Category != null) ? i.Product.Category.NameAr : "عام",
                i.Quantity,
                i.LineTotal,
                Cost = i.Product != null ? i.Product.CostPrice : 0m
            })
            .ToListAsync(ct);

        var returned = await _db.SaleReturnItems
            .Where(ri => !ri.IsDeleted && ri.SaleReturn!.ReturnedAt >= from && ri.SaleReturn!.ReturnedAt <= to)
            .GroupBy(ri => ri.ProductNameSnapshot)
            .Select(g => new { Name = g.Key, Qty = g.Sum(x => x.Quantity) })
            .ToListAsync(ct);
        var returnedMap = returned.ToDictionary(r => r.Name, r => r.Qty);

        return items
            .GroupBy(i => new { i.Sku, i.ProductName, i.CategoryName })
            .Select(g =>
            {
                var qty = g.Sum(x => x.Quantity);
                var rev = g.Sum(x => x.LineTotal);
                var totalCost = g.Sum(x => x.Cost * x.Quantity);
                var back = returnedMap.TryGetValue(g.Key.ProductName, out var r) ? r : 0m;
                return new ProductSalesReportDto(
                    g.Key.Sku,
                    g.Key.ProductName,
                    g.Key.CategoryName,
                    qty,
                    rev,
                    totalCost,
                    rev - totalCost,
                    back
                );
            })
            .OrderByDescending(x => x.Revenue)
            .ToList();
    }

    public async Task<List<CustomerDebtReportDto>> GetCustomerDebtReportAsync(CancellationToken ct)
    {
        return await _db.Customers
            .Include(c => c.Sales)
            .Where(c => !c.IsDeleted && c.CreditBalance > 0)
            .OrderByDescending(c => c.CreditBalance)
            .Select(c => new CustomerDebtReportDto(
                c.Id,
                c.FullName,
                c.Phone,
                c.CreditBalance,
                c.Sales.Where(s => !s.IsDeleted).Sum(s => s.Total)
            ))
            .ToListAsync(ct);
    }

    public async Task<InventoryStatusReportDto> GetInventoryStatusReportAsync(CancellationToken ct)
    {
        var products = await _db.Products
            .Include(p => p.Category)
            .Where(p => !p.IsDeleted && p.IsActive && p.TrackStock)
            .ToListAsync(ct);

        var totalItems = products.Count;
        var totalQty = products.Sum(p => p.StockQty);
        var totalCost = products.Sum(p => p.StockQty * p.CostPrice);
        var totalRetail = products.Sum(p => p.StockQty * p.SellPrice);
        var projectedProfit = totalRetail - totalCost;

        var lowStock = products
            .Where(p => p.StockQty <= p.MinStockQty)
            .OrderBy(p => p.StockQty)
            .Select(p => new LowStockItemReportDto(
                p.Sku,
                p.NameAr,
                p.StockQty,
                p.MinStockQty,
                p.Category?.NameAr ?? "عام"
            ))
            .ToList();

        return new InventoryStatusReportDto(
            totalItems, totalQty, totalCost, totalRetail, projectedProfit, lowStock
        );
    }
}
