using System.Collections.Generic;
using ExDeanon.Models;

namespace ExDeanon.Services;

public interface IPricingService
{
    PricingReport BuildUpdatedPrices(
        IReadOnlyList<PriceRecord> normalizedRecords,
        bool useGlobalMarkupMode = false);
}
