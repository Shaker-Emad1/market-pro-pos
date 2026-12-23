using MarketPro.Domain.Enums;

namespace MarketPro.Application.Pos.Dtos;

public record PosProductDto(
    Guid Id,
    string Sku,
    string? Barcode,
    string NameAr,
    string? NameEn,
    decimal SellPrice,
    decimal? DiscountPrice,
    decimal TaxRate,
    decimal StockQty,
    UnitType Unit,
    string? ImageUrl,
    Guid CategoryId,
    string CategoryNameAr
);

public record PosCategoryDto(
    Guid Id,
    string NameAr,
    string? IconName,
    string? ColorHex,
    int ProductCount
);

public record CartItemDto(Guid ProductId, decimal Quantity, decimal? OverrideUnitPrice, decimal LineDiscount);

/// <summary>One tender of a split payment (cash + card on the same invoice).</summary>
public record PaymentSplitDto(PaymentMethod Method, decimal Amount);

public record CreateSaleRequest(
    Guid? CustomerId,
    PaymentMethod PaymentMethod,
    decimal PaidAmount,
    decimal DiscountAmount,
    string? Notes,
    List<CartItemDto> Items,
    List<PaymentSplitDto>? Payments = null,
    string? ClientRequestId = null
);

public record SaleSummaryDto(
    Guid Id,
    string InvoiceNumber,
    DateTime SaleDate,
    decimal SubTotal,
    decimal DiscountAmount,
    decimal TaxAmount,
    decimal Total,
    decimal PaidAmount,
    decimal ChangeAmount,
    PaymentMethod PaymentMethod,
    string CashierName,
    string? CustomerName,
    List<SaleLineDto> Items,
    string QrPayload,
    StoreInfoDto Store,
    decimal DueAmount = 0m,
    decimal ReturnedAmount = 0m,
    bool IsCancelled = false,
    List<PaymentSplitDto>? Payments = null
);

public record StoreInfoDto(
    string NameAr,
    string NameEn,
    string AddressAr,
    string Phone,
    string TaxNumber,
    string Currency,
    string LogoUrl,
    string FooterAr,
    string FooterEn,
    int ReceiptWidthMm
);

public record SaleLineDto(
    string ProductName,
    decimal Quantity,
    decimal UnitPrice,
    decimal DiscountAmount,
    decimal TaxRate,
    decimal LineTotal,
    UnitType Unit
);

// ---------------------------------------------------------------- list/detail

public record SaleQuery(
    DateTime? From = null,
    DateTime? To = null,
    string? Search = null,
    bool? CancelledOnly = null,
    int Page = 1,
    int PageSize = 25
);

public record SaleListDto(
    Guid Id,
    string InvoiceNumber,
    DateTime SaleDate,
    decimal SubTotal,
    decimal DiscountAmount,
    decimal TaxAmount,
    decimal Total,
    decimal PaidAmount,
    decimal ChangeAmount,
    decimal DueAmount,
    decimal ReturnedAmount,
    bool IsCancelled,
    PaymentMethod PaymentMethod,
    string? CustomerName,
    List<PaymentSplitDto> Payments
);

public record SaleLineDetailDto(
    Guid Id,
    Guid ProductId,
    string ProductName,
    decimal Quantity,
    decimal UnitPrice,
    decimal DiscountAmount,
    decimal TaxRate,
    decimal LineTotal,
    decimal ReturnedQuantity
);

public record SaleDetailDto(
    Guid Id,
    string InvoiceNumber,
    DateTime SaleDate,
    decimal SubTotal,
    decimal DiscountAmount,
    decimal TaxAmount,
    decimal Total,
    decimal PaidAmount,
    decimal ChangeAmount,
    decimal DueAmount,
    decimal ReturnedAmount,
    bool IsCancelled,
    DateTime? CancelledAt,
    PaymentMethod PaymentMethod,
    string CashierName,
    string? CustomerName,
    string? Notes,
    List<SaleLineDetailDto> Items,
    List<PaymentSplitDto> Payments,
    List<SaleReturnDto> Returns
);

// ------------------------------------------------------------------- returns

public record ReturnLineDto(Guid SaleItemId, decimal Quantity);

public record CreateReturnRequest(List<ReturnLineDto> Items, string? Reason = null);

public record SaleReturnLineDto(Guid SaleItemId, string ProductName, decimal Quantity, decimal RefundAmount);

public record SaleReturnDto(
    Guid Id,
    string ReturnNumber,
    DateTime ReturnedAt,
    decimal RefundAmount,
    string? Reason,
    bool IsFullCancel,
    List<SaleReturnLineDto> Items
);

public record SaleReturnResultDto(
    Guid ReturnId,
    string ReturnNumber,
    DateTime ReturnedAt,
    decimal RefundAmount,
    decimal CashRefund,
    decimal DebtOffset,
    Guid SaleId,
    string InvoiceNumber,
    decimal SaleReturnedAmount,
    decimal SaleDueAmount,
    bool SaleIsCancelled,
    List<SaleReturnLineDto> Items
);
