using System.Collections.Generic;

namespace ExDeanon.Models;

public sealed class PricingReport
{
    public required IReadOnlyList<string> FagotColumns { get; init; }
    public required IReadOnlyList<string> FtpSupplierColumns { get; init; }
    public required IReadOnlyList<string> CompetitorColumns { get; init; }
    public required IReadOnlyList<PricingRow> Rows { get; init; }
    public IReadOnlyList<string> PriceWarnings { get; init; } = [];

    public bool UseGlobalMarkupMode { get; init; }
    public decimal? GlobalSuggestedMarkupPercent { get; init; }
}
