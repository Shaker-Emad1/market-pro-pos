using MarketPro.Application.Common;
using MarketPro.Application.Common.Interfaces;
using MarketPro.Application.Common.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace MarketPro.Application.Dashboard;

public interface IDashboardService
{
    Task<DashboardSummaryDto> GetSummaryAsync(CancellationToken ct);
}

public record DashboardSummaryDto(
    decimal TodaySales,
    int TodayInvoices,
    decimal AverageBasket,
    int LowStockCount,
    int ActiveProducts,
    List<DailySalesPointDto> Last7Days,
    List<TopProductDto> TopProducts,
    List<LowStockItemDto> LowStockItems,
    decimal TodayReturns = 0m,
    decimal TodayNetSales = 0m
);

public record DailySalesPointDto(string Label, decimal Total);
public record TopProductDto(string Name, decimal Quantity, decimal Revenue);
public record LowStockItemDto(string Name, decimal StockQty, string Sku);

public class DashboardService : IDashboardService
{
    private readonly IAppDbContext _db;
    private readonly StoreSettings _store;

    public DashboardService(IAppDbContext db, IOptions<StoreSettings> store)
    {
        _db = db;
        _store = store.Value;
    }

    public async Task<DashboardSummaryDto> GetSummaryAsync(CancellationToken ct)
    {
        // "Today" is the shop's local day, not the UTC day.
        var todayStart = StoreClock.LocalDayStartUtc(_store.TimeZone);
        var weekStart = StoreClock.LocalDayStartUtc(_store.TimeZone, DateTime.UtcNow.AddDays(-6));

        var todayList = await _db.Sales
            .Where(s => !s.IsDeleted && !s.IsCancelled && s.SaleDate >= todayStart)
            .Select(s => new { s.Total, s.SaleDate })
            .ToListAsync(ct);

        var todaySales = todayList.Sum(s => s.Total);
        var todayInvoices = todayList.Count;

        var todayReturns = await _db.SaleReturns
            .Where(r => !r.IsDeleted && r.ReturnedAt >= todayStart)
            .SumAsync(r => (decimal?)r.RefundAmount, ct) ?? 0m;

        var avgBasket = todayInvoices == 0 ? 0m : Math.Round(todaySales / todayInvoices, 2);

        var lowStock = await _db.Products
            .Where(p => !p.IsDeleted && p.IsActive && p.TrackStock && p.StockQty <= p.MinStockQty)
            .OrderBy(p => p.StockQty)
            .Take(8)
            .Select(p => new LowStockItemDto(p.NameAr, p.StockQty, p.Sku))
            .ToListAsync(ct);

        var lowCount = await _db.Products.CountAsync(
            p => !p.IsDeleted && p.IsActive && p.TrackStock && p.StockQty <= p.MinStockQty, ct);

        var activeProducts = await _db.Products.CountAsync(p => !p.IsDeleted && p.IsActive, ct);

        var weekSalesList = await _db.Sales
            .Where(s => !s.IsDeleted && !s.IsCancelled && s.SaleDate >= weekStart)
            .Select(s => new { s.SaleDate, s.Total })
            .ToListAsync(ct);

        var weekSales = weekSalesList
            .GroupBy(s => StoreClock.LocalDate(s.SaleDate, _store.TimeZone).Date)
            .Select(g => new { Date = g.Key, Total = g.Sum(x => x.Total) })
            .ToList();

        var dayMap = weekSales.ToDictionary(x => x.Date, x => x.Total);
        var startLocalDate = StoreClock.LocalDate(weekStart, _store.TimeZone).Date;
        var last7 = Enumerable.Range(0, 7)
            .Select(i => startLocalDate.AddDays(i))
            .Select(d => new DailySalesPointDto(
                d.ToString("ddd"),
                dayMap.TryGetValue(d, out var v) ? v : 0m))
            .ToList();

        var monthStart = StoreClock.LocalDayStartUtc(_store.TimeZone, DateTime.UtcNow.AddDays(-30));

        var saleItemsList = await _db.SaleItems
            .Where(i => !i.IsDeleted && !i.Sale!.IsCancelled && i.Sale!.SaleDate >= monthStart)
            .Select(i => new { i.ProductNameSnapshot, i.Quantity, i.LineTotal })
            .ToListAsync(ct);

        var top = saleItemsList
            .GroupBy(i => i.ProductNameSnapshot)
            .Select(g => new TopProductDto(
                g.Key ?? "Unknown",
                g.Sum(x => x.Quantity),
                g.Sum(x => x.LineTotal)))
            .OrderByDescending(x => x.Revenue)
            .Take(5)
            .ToList();

        return new DashboardSummaryDto(
            todaySales, todayInvoices, avgBasket,
            lowCount, activeProducts, last7, top, lowStock,
            todayReturns, todaySales - todayReturns);
    }
}
