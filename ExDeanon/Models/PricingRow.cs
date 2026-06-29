using System.Collections.Generic;

namespace ExDeanon.Models;

public sealed class PricingRow
{
    public required string ProductKey { get; init; }
    public required string ProductName { get; init; }
    public string? ProductCode { get; init; }
    public string? Manufacturer { get; init; }
    public string? Country { get; init; }
    public decimal? TopListPrice { get; init; }

    public required Dictionary<string, decimal?> OwnPrices { get; init; }
    public required Dictionary<string, decimal?> FtpSupplierPrices { get; init; }
    public required Dictionary<string, decimal?> CompetitorPrices { get; init; }

    /// <summary>Минимум по нашим ценам (только наш прайс).</summary>
    public decimal? BaseOurPrice { get; init; }

    public decimal? MinExternalPrice { get; init; }
    public decimal? AppliedPercent { get; init; }
    public decimal? FinalPrice { get; init; }

    public decimal? SupplierUnitPrice { get; init; }
    public decimal? SuggestedMarkupPercent { get; init; }
}
