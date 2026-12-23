using MarketPro.Domain.Common;

namespace MarketPro.Domain.Entities;

/// <summary>
/// A customer return against a paid invoice: full (cancel) or partial.
/// Stock goes back in through InventoryMovements, money goes out as RefundAmount.
/// </summary>
public class SaleReturn : BaseEntity
{
    public Guid SaleId { get; set; }
    public Sale? Sale { get; set; }

    public string ReturnNumber { get; set; } = string.Empty;
    public DateTime ReturnedAt { get; set; } = DateTime.UtcNow;
    public decimal RefundAmount { get; set; }
    public string? Reason { get; set; }
    public Guid UserId { get; set; }
    public bool IsFullCancel { get; set; }

    public ICollection<SaleReturnItem> Items { get; set; } = new List<SaleReturnItem>();
}

public class SaleReturnItem : BaseEntity
{
    public Guid SaleReturnId { get; set; }
    public SaleReturn? SaleReturn { get; set; }

    public Guid SaleItemId { get; set; }
    public SaleItem? SaleItem { get; set; }

    public Guid ProductId { get; set; }
    public string ProductNameSnapshot { get; set; } = string.Empty;
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal RefundAmount { get; set; }
}
