using System.Collections.Generic;
using System.Linq;

namespace ExDeanon.Services.Pricing;

/// <summary>
/// Локальный «движок» ценообразования: наценка от закупа и общая наценка по портфелю (без Web API).
/// Розница = закуп × (1 + p/100) ⇒ p = 100 × (розница/закуп − 1).
/// </summary>
public static class MarkupPricingEngine
{
    public static bool TryComputeMarkupPercent(decimal supplierUnitPrice, decimal targetRetailPrice, out decimal markupPercent)
    {
        if (supplierUnitPrice <= 0m)
        {
            markupPercent = 0m;
            return false;
        }

        markupPercent = (targetRetailPrice / supplierUnitPrice - 1m) * 100m;
        return true;
    }

    /// <summary>
    /// Одна наценка G на все товары: нужно G ≤ mᵢ для каждой позиции ⇒ безопасное значение — минимум из mᵢ.
    /// </summary>
    public static decimal? ComputeGlobalSuggestedMarkup(IReadOnlyList<decimal> perRowSuggestedMarkups)
    {
        if (perRowSuggestedMarkups is null || perRowSuggestedMarkups.Count == 0)
        {
            return null;
        }

        return perRowSuggestedMarkups.Min();
    }
}
