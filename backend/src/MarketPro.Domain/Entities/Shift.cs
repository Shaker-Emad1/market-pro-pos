using MarketPro.Domain.Common;

namespace MarketPro.Domain.Entities;

public enum ShiftStatus
{
    Open = 1,
    Closed = 2
}

/// <summary>
/// A cashier shift: the drawer opens with counted cash, collects sales and cash
/// expenses, and closes with a counted amount. Expected and variance are stored
/// so the day's reconciliation is auditable later.
/// </summary>
public class Shift : BaseEntity
{
    public DateTime OpenedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ClosedAt { get; set; }
    public ShiftStatus Status { get; set; } = ShiftStatus.Open;

    public decimal OpeningCash { get; set; }
    public decimal ExpectedCash { get; set; }
    public decimal CountedCash { get; set; }
    public decimal Variance { get; set; }

    public Guid OpenedByUserId { get; set; }
    public Guid? ClosedByUserId { get; set; }
    public string? Notes { get; set; }

    public ICollection<CashExpense> Expenses { get; set; } = new List<CashExpense>();
}

public class CashExpense : BaseEntity
{
    public Guid ShiftId { get; set; }
    public Shift? Shift { get; set; }

    public decimal Amount { get; set; }
    public string Reason { get; set; } = string.Empty;
    public Guid UserId { get; set; }
}
