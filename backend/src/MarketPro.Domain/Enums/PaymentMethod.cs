namespace MarketPro.Domain.Enums;

public enum PaymentMethod
{
    Cash = 1,
    Card = 2,
    Credit = 3,
    /// <summary>Split tender: cash and card on the same invoice.</summary>
    Mixed = 4
}
