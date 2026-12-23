using MarketPro.Domain.Common;
using MarketPro.Domain.Enums;

namespace MarketPro.Domain.Entities;

/// <summary>
/// One tender line of a sale: how much was handed over with which method.
/// A cash+card checkout produces two rows; a plain cash sale produces one.
/// </summary>
public class SalePayment : BaseEntity
{
    public Guid SaleId { get; set; }
    public Sale? Sale { get; set; }

    public PaymentMethod Method { get; set; }
    public decimal Amount { get; set; }
}
