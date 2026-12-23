namespace MarketPro.Application.Common.Settings;

/// <summary>
/// Store-level branding and tax info, surfaced to the SPA so the receipt
/// renderer prints the shop's own details. Nothing here is invented: the tax
/// number stays blank until the shop enters its real one.
/// </summary>
public class StoreSettings
{
    public string NameAr { get; set; } = "ماركت برو";
    public string NameEn { get; set; } = "Market Pro";
    public string AddressAr { get; set; } = "";
    public string Phone { get; set; } = "";
    public string TaxNumber { get; set; } = "";
    public string Currency { get; set; } = "ج.م";
    public string LogoUrl { get; set; } = "";
    public string FooterAr { get; set; } = "شكراً لتسوقكم معنا";
    public string FooterEn { get; set; } = "Thank you for shopping with us";
    public int ReceiptWidthMm { get; set; } = 58;

    /// <summary>
    /// IANA time zone the shop runs on. "Today", the invoice number date and
    /// report day buckets are all computed in this zone, while rows are stored UTC.
    /// </summary>
    public string TimeZone { get; set; } = "Africa/Cairo";
}
