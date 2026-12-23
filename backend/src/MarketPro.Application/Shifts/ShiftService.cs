using MarketPro.Application.Common;
using MarketPro.Application.Common.Interfaces;
using MarketPro.Application.Common.Settings;
using MarketPro.Domain.Entities;
using MarketPro.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace MarketPro.Application.Shifts;

public interface IShiftService
{
    Task<ShiftSummaryDto?> GetCurrentAsync(CancellationToken ct);
    Task<Result<ShiftSummaryDto>> OpenAsync(OpenShiftRequest req, Guid userId, CancellationToken ct);
    Task<Result<CashExpenseDto>> AddExpenseAsync(Guid shiftId, CreateExpenseRequest req, Guid userId, CancellationToken ct);
    Task<Result<ShiftSummaryDto>> CloseAsync(Guid shiftId, CloseShiftRequest req, Guid userId, CancellationToken ct);
    Task<PagedResult<ShiftSummaryDto>> GetHistoryAsync(int page, int pageSize, CancellationToken ct);
}

public record OpenShiftRequest(decimal OpeningCash, string? Notes);
public record CreateExpenseRequest(decimal Amount, string Reason);
public record CloseShiftRequest(decimal CountedCash, string? Notes);

public record CashExpenseDto(Guid Id, decimal Amount, string Reason, DateTime CreatedAt);

public record ShiftSummaryDto(
    Guid Id,
    DateTime OpenedAt,
    DateTime? ClosedAt,
    string Status,
    decimal OpeningCash,
    decimal CashSales,
    decimal CashRefunds,
    decimal CashExpenses,
    decimal ExpectedCash,
    decimal CountedCash,
    decimal Variance,
    int InvoiceCount,
    decimal TotalSales,
    string? Notes,
    List<CashExpenseDto> Expenses
);

public class ShiftService : IShiftService
{
    private readonly IAppDbContext _db;
    private readonly StoreSettings _store;

    public ShiftService(IAppDbContext db, IOptions<StoreSettings> store)
    {
        _db = db;
        _store = store.Value;
    }

    private static decimal R(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

    public async Task<ShiftSummaryDto?> GetCurrentAsync(CancellationToken ct)
    {
        var shift = await _db.Shifts.Include(s => s.Expenses)
            .Where(s => s.Status == ShiftStatus.Open)
            .OrderByDescending(s => s.OpenedAt)
            .FirstOrDefaultAsync(ct);

        return shift == null ? null : await BuildAsync(shift, ct);
    }

    public async Task<Result<ShiftSummaryDto>> OpenAsync(OpenShiftRequest req, Guid userId, CancellationToken ct)
    {
        if (req.OpeningCash < 0)
            return Result<ShiftSummaryDto>.Fail("مبلغ فتح الوردية لا يمكن أن يكون سالباً");

        var alreadyOpen = await _db.Shifts.AnyAsync(s => s.Status == ShiftStatus.Open, ct);
        if (alreadyOpen)
            return Result<ShiftSummaryDto>.Fail("فيه وردية مفتوحة بالفعل — اقفلها الأول");

        var shift = new Shift
        {
            OpenedAt = DateTime.UtcNow,
            OpeningCash = R(req.OpeningCash),
            OpenedByUserId = userId,
            Status = ShiftStatus.Open,
            Notes = req.Notes
        };

        _db.Shifts.Add(shift);
        await _db.SaveChangesAsync(ct);

        return Result<ShiftSummaryDto>.Ok(await BuildAsync(shift, ct));
    }

    public async Task<Result<CashExpenseDto>> AddExpenseAsync(Guid shiftId, CreateExpenseRequest req, Guid userId, CancellationToken ct)
    {
        var shift = await _db.Shifts.FirstOrDefaultAsync(s => s.Id == shiftId && !s.IsDeleted, ct);
        if (shift == null) return Result<CashExpenseDto>.Fail("الوردية غير موجودة");
        if (shift.Status != ShiftStatus.Open) return Result<CashExpenseDto>.Fail("الوردية مقفولة");

        if (req.Amount <= 0) return Result<CashExpenseDto>.Fail("المصروف يجب أن يكون أكبر من الصفر");
        if (string.IsNullOrWhiteSpace(req.Reason)) return Result<CashExpenseDto>.Fail("سبب المصروف مطلوب");

        var expense = new CashExpense
        {
            ShiftId = shiftId,
            Amount = R(req.Amount),
            Reason = req.Reason.Trim(),
            UserId = userId
        };

        _db.CashExpenses.Add(expense);
        await _db.SaveChangesAsync(ct);

        return Result<CashExpenseDto>.Ok(new CashExpenseDto(expense.Id, expense.Amount, expense.Reason, expense.CreatedAt));
    }

    public async Task<Result<ShiftSummaryDto>> CloseAsync(Guid shiftId, CloseShiftRequest req, Guid userId, CancellationToken ct)
    {
        var shift = await _db.Shifts.Include(s => s.Expenses)
            .FirstOrDefaultAsync(s => s.Id == shiftId && !s.IsDeleted, ct);
        if (shift == null) return Result<ShiftSummaryDto>.Fail("الوردية غير موجودة");
        if (shift.Status != ShiftStatus.Open) return Result<ShiftSummaryDto>.Fail("الوردية مقفولة بالفعل");

        if (req.CountedCash < 0)
            return Result<ShiftSummaryDto>.Fail("المبلغ المعدود لا يمكن أن يكون سالباً");

        var live = await BuildAsync(shift, ct);

        shift.ExpectedCash = live.ExpectedCash;
        shift.CountedCash = R(req.CountedCash);
        shift.Variance = R(shift.CountedCash - shift.ExpectedCash);
        shift.ClosedAt = DateTime.UtcNow;
        shift.ClosedByUserId = userId;
        shift.Status = ShiftStatus.Closed;
        if (!string.IsNullOrWhiteSpace(req.Notes)) shift.Notes = req.Notes;

        await _db.SaveChangesAsync(ct);

        return Result<ShiftSummaryDto>.Ok(await BuildAsync(shift, ct));
    }

    public async Task<PagedResult<ShiftSummaryDto>> GetHistoryAsync(int page, int pageSize, CancellationToken ct)
    {
        var total = await _db.Shifts.CountAsync(s => !s.IsDeleted, ct);
        var p = Math.Max(1, page);
        var ps = Math.Clamp(pageSize, 1, 100);

        var rows = await _db.Shifts.Include(s => s.Expenses)
            .Where(s => !s.IsDeleted)
            .OrderByDescending(s => s.OpenedAt)
            .Skip((p - 1) * ps).Take(ps)
            .ToListAsync(ct);

        var items = new List<ShiftSummaryDto>();
        foreach (var s in rows) items.Add(await BuildAsync(s, ct));

        return new PagedResult<ShiftSummaryDto> { Items = items, TotalCount = total, Page = p, PageSize = ps };
    }

    private async Task<ShiftSummaryDto> BuildAsync(Shift shift, CancellationToken ct)
    {
        var end = shift.ClosedAt ?? DateTime.UtcNow;

        var sales = await _db.Sales
            .Include(s => s.Payments)
            .Where(s => !s.IsDeleted && s.SaleDate >= shift.OpenedAt && s.SaleDate <= end)
            .ToListAsync(ct);

        // Cash actually left in the drawer: what was tendered in cash, minus change handed back.
        var cashSales = R(sales
            .SelectMany(s => s.Payments)
            .Where(p => p.Method == PaymentMethod.Cash)
            .Sum(p => p.Amount) - sales.Sum(s => s.ChangeAmount));

        var cashRefunds = R(await _db.SaleReturns
            .Where(r => !r.IsDeleted && r.ReturnedAt >= shift.OpenedAt && r.ReturnedAt <= end)
            .SumAsync(r => (decimal?)r.RefundAmount, ct) ?? 0m);

        var expenses = R(shift.Expenses.Where(e => !e.IsDeleted).Sum(e => e.Amount));

        var expected = R(shift.OpeningCash + cashSales - cashRefunds - expenses);
        var counted = shift.Status == ShiftStatus.Closed ? shift.CountedCash : 0m;
        var variance = shift.Status == ShiftStatus.Closed ? R(counted - expected) : 0m;

        return new ShiftSummaryDto(
            shift.Id, shift.OpenedAt, shift.ClosedAt,
            shift.Status == ShiftStatus.Open ? "Open" : "Closed",
            shift.OpeningCash, cashSales, cashRefunds, expenses,
            shift.Status == ShiftStatus.Closed ? shift.ExpectedCash : expected,
            counted, variance,
            sales.Count, R(sales.Sum(s => s.Total)),
            shift.Notes,
            shift.Expenses.Where(e => !e.IsDeleted)
                .OrderBy(e => e.CreatedAt)
                .Select(e => new CashExpenseDto(e.Id, e.Amount, e.Reason, e.CreatedAt)).ToList()
        );
    }
}
