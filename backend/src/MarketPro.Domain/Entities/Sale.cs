using MarketPro.Domain.Common;
using MarketPro.Domain.Enums;

namespace MarketPro.Domain.Entities;

public class Sale : BaseEntity
{
    public string InvoiceNumber { get; set; } = string.Empty;
    public DateTime SaleDate { get; set; } = DateTime.UtcNow;

    public decimal SubTotal { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal Total { get; set; }
    public decimal PaidAmount { get; set; }
    public decimal ChangeAmount { get; set; }

    /// <summary>What the customer still owes on this invoice (credit sales only).</summary>
    public decimal DueAmount { get; set; }

    /// <summary>Money already handed back through partial returns.</summary>
    public decimal ReturnedAmount { get; set; }

    public bool IsCancelled { get; set; }
    public DateTime? CancelledAt { get; set; }

    /// <summary>
    /// Idempotency key sent by the POS screen per checkout. A double click or a
    /// retried request with the same key returns the original invoice instead of
    /// creating a second one.
    /// </summary>
    public string? ClientRequestId { get; set; }

    public PaymentMethod PaymentMethod { get; set; } = PaymentMethod.Cash;
    public string? Notes { get; set; }

    public Guid? CustomerId { get; set; }
    public Customer? Customer { get; set; }

    public Guid CashierId { get; set; }
    public User? Cashier { get; set; }

    public ICollection<SaleItem> Items { get; set; } = new List<SaleItem>();
    public ICollection<SalePayment> Payments { get; set; } = new List<SalePayment>();
    public ICollection<SaleReturn> Returns { get; set; } = new List<SaleReturn>();
}
