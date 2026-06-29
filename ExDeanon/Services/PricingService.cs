using System;
using System.Collections.Generic;
using System.Linq;
using ExDeanon.Models;
using ExDeanon.Services.Pricing;

namespace ExDeanon.Services;

public sealed class PricingService : IPricingService
{
    public PricingReport BuildUpdatedPrices(
        IReadOnlyList<PriceRecord> normalizedRecords,
        bool useGlobalMarkupMode = false)
    {
        IReadOnlyList<string> fagotColumns = DistinctColumns(normalizedRecords, PriceSourceType.Fagot);
        IReadOnlyList<string> ftpColumns = DistinctColumns(normalizedRecords, PriceSourceType.FtpSupplier);
        IReadOnlyList<string> competitorColumns = DistinctColumns(normalizedRecords, PriceSourceType.Competitor);

        var warnings = new List<string>();

        var fagotEan13ToKey = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (PriceRecord r in normalizedRecords.Where(r => r.SourceType == PriceSourceType.Fagot))
        {
            string ean = NormalizeEan13(r.Ean13);
            string nameKey = NormalizeForMatch(r.ProductKey);
            if (ean.Length > 0 && !fagotEan13ToKey.ContainsKey(ean))
            {
                fagotEan13ToKey[ean] = nameKey;
            }
        }

        var rows = normalizedRecords
            .GroupBy(r => ResolveGroupKey(r, fagotEan13ToKey), StringComparer.OrdinalIgnoreCase)
            .Select(group =>
            {
                List<PriceRecord> candidates = group.ToList();

                // Метаданные берём из Фагот-записи, если она есть в группе
                PriceRecord? fagotMeta = candidates.FirstOrDefault(x => x.SourceType == PriceSourceType.Fagot);
                PriceRecord meta = fagotMeta ?? candidates.First();

                string displayName = (fagotMeta?.ProductName?.Trim() is { Length: > 0 } fn)
                    ? fn
                    : candidates.Select(x => x.ProductName).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x))?.Trim()
                      ?? meta.ProductName.Trim();

                string productKey = fagotMeta?.ProductKey ?? meta.ProductKey;

                var fagot = BuildColumnMap(candidates, fagotColumns, PriceSourceType.Fagot, displayName);
                var ftp = BuildColumnMap(candidates, ftpColumns, PriceSourceType.FtpSupplier, displayName);
                var competitors = BuildColumnMap(candidates, competitorColumns, PriceSourceType.Competitor, displayName);

                decimal? baseOur = MinPositiveNullable(
                    fagot.Values.Where(v => v.HasValue).Select(v => v!.Value));

                IEnumerable<decimal> externalValues = competitors.Values
                    .Concat(ftp.Values)
                    .Where(v => v.HasValue)
                    .Select(v => v!.Value);
                decimal? minExternal = MinPositiveNullable(externalValues);

                // Предупреждение: цена конкурента/поставщика менее 10% от нашей цены — вероятно лишний матч.
                if (baseOur.HasValue && baseOur.Value > 0m &&
                    minExternal.HasValue && minExternal.Value > 0m &&
                    minExternal.Value < baseOur.Value * 0.1m)
                {
                    var culprits = candidates
                        .Where(r => (r.SourceType == PriceSourceType.FtpSupplier || r.SourceType == PriceSourceType.Competitor)
                                 && r.Price > 0m && r.Price <= minExternal.Value * 1.01m)
                        .Select(r => $"«{r.ProductName}» ({r.PriceListName}) = {r.Price:0.##}")
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToList();

                    string culpritList = culprits.Count > 0
                        ? string.Join("; ", culprits)
                        : "неизвестно";

                    lock (warnings)
                    {
                        warnings.Add(
                            $"⚠ Подозрительная цена [{displayName}]: внешняя {minExternal.Value:0.##} << Фагот {baseOur.Value:0.##}. " +
                            $"Источник: {culpritList}");
                    }
                }

                // Итоговая цена — на 1 ниже самой дешёвой внешней цены (конкурент/поставщик),
                // т.е. подрезаем минимального конкурента. Если внешних цен нет — наша цена.
                // Пример: самый дешёвый конкурент 195 → итоговая 194.
                const decimal undercutStep = 1m;
                decimal? finalPrice = minExternal.HasValue
                    ? Math.Max(0m, minExternal.Value - undercutStep)
                    : baseOur;

                decimal? appliedPercent = null;
                if (baseOur.HasValue && baseOur.Value > 0m && finalPrice.HasValue)
                {
                    appliedPercent = (finalPrice.Value - baseOur.Value) / baseOur.Value * 100m;
                }

                List<decimal> supplierValues = candidates
                    .Where(x => x.SupplierUnitPrice.HasValue && x.SupplierUnitPrice.Value > 0m)
                    .Select(x => x.SupplierUnitPrice!.Value)
                    .ToList();
                decimal? supplierUnit = supplierValues.Count > 0 ? supplierValues.Min() : null;

                decimal? suggestedMarkup = null;
                if (supplierUnit.HasValue && finalPrice.HasValue &&
                    MarkupPricingEngine.TryComputeMarkupPercent(supplierUnit.Value, finalPrice.Value, out decimal mk))
                {
                    suggestedMarkup = mk;
                }

                return new PricingRow
                {
                    ProductKey = productKey,
                    ProductName = displayName,
                    ProductCode = string.IsNullOrWhiteSpace(meta.ProductCode) ? null : meta.ProductCode.Trim(),
                    Manufacturer = string.IsNullOrWhiteSpace(meta.Manufacturer) ? null : meta.Manufacturer.Trim(),
                    Country = string.IsNullOrWhiteSpace(meta.Country) ? null : meta.Country.Trim(),
                    TopListPrice = candidates.Select(x => x.TopListPrice).FirstOrDefault(x => x.HasValue),
                    FagotPrices = fagot,
                    FtpSupplierPrices = ftp,
                    CompetitorPrices = competitors,
                    BaseOurPrice = baseOur,
                    MinExternalPrice = minExternal,
                    AppliedPercent = appliedPercent,
                    FinalPrice = finalPrice,
                    SupplierUnitPrice = supplierUnit,
                    SuggestedMarkupPercent = suggestedMarkup
                };
            })
            .OrderBy(r => r.ProductKey, StringComparer.OrdinalIgnoreCase)
            .ToList();

        bool hasFagotSource = normalizedRecords.Any(r => r.SourceType == PriceSourceType.Fagot);
        if (hasFagotSource)
        {
            rows = rows
                .Where(r => r.FagotPrices.Values.Any(v => v is > 0m))
                .ToList();
        }

        List<decimal> globalPool = rows
            .Where(r => r.MinExternalPrice.HasValue && r.MinExternalPrice.Value > 0m && r.SuggestedMarkupPercent.HasValue)
            .Select(r => r.SuggestedMarkupPercent!.Value)
            .ToList();
        decimal? globalMarkup = MarkupPricingEngine.ComputeGlobalSuggestedMarkup(globalPool);

        return new PricingReport
        {
            FagotColumns = fagotColumns,
            FtpSupplierColumns = ftpColumns,
            CompetitorColumns = competitorColumns,
            Rows = rows,
            PriceWarnings = warnings,
            UseGlobalMarkupMode = useGlobalMarkupMode,
            GlobalSuggestedMarkupPercent = globalMarkup
        };
    }

    private static IReadOnlyList<string> DistinctColumns(IReadOnlyList<PriceRecord> records, PriceSourceType type)
    {
        return records
            .Where(r => r.SourceType == type)
            .Select(r => r.PriceListName)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(x => x)
            .ToList();
    }

    private static Dictionary<string, decimal?> BuildColumnMap(
        IReadOnlyList<PriceRecord> records,
        IReadOnlyList<string> columns,
        PriceSourceType type,
        string? preferredName = null)
    {
        string normalizedPreferred = string.IsNullOrWhiteSpace(preferredName)
            ? string.Empty
            : NormalizeForMatch(preferredName);

        // exactByColumn: минимум только среди строк с точным совпадением имени товара Фагота
        var exactByColumn = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        var minByColumn = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);

        foreach (PriceRecord rec in records)
        {
            if (rec.SourceType != type || rec.Price <= 0m)
            {
                continue;
            }

            if (!minByColumn.TryGetValue(rec.PriceListName, out decimal existing) || rec.Price < existing)
            {
                minByColumn[rec.PriceListName] = rec.Price;
            }

            if (normalizedPreferred.Length > 0 &&
                NormalizeForMatch(rec.ProductName) == normalizedPreferred)
            {
                if (!exactByColumn.TryGetValue(rec.PriceListName, out decimal exactExisting) ||
                    rec.Price < exactExisting)
                {
                    exactByColumn[rec.PriceListName] = rec.Price;
                }
            }
        }

        var map = new Dictionary<string, decimal?>(columns.Count, StringComparer.OrdinalIgnoreCase);
        foreach (string col in columns)
        {
            // Приоритет: точное совпадение имени → иначе глобальный минимум
            if (exactByColumn.TryGetValue(col, out decimal exactMin))
                map[col] = exactMin;
            else
                map[col] = minByColumn.TryGetValue(col, out decimal min) ? min : null;
        }

        return map;
    }

    private static string ResolveGroupKey(PriceRecord r, IReadOnlyDictionary<string, string> fagotEan13ToKey)
    {
        if (r.SourceType != PriceSourceType.Fagot)
        {
            string ean = NormalizeEan13(r.Ean13);
            if (ean.Length > 0 && fagotEan13ToKey.TryGetValue(ean, out string? mappedKey))
            {
                return mappedKey;
            }
        }

        return NormalizeForMatch(r.ProductKey);
    }

    private static string NormalizeEan13(string? s)
    {
        if (string.IsNullOrWhiteSpace(s))
        {
            return string.Empty;
        }

        var digits = new System.Text.StringBuilder(13);
        foreach (char c in s)
        {
            if (char.IsDigit(c))
            {
                digits.Append(c);
            }
        }

        return digits.Length > 0 ? digits.ToString() : string.Empty;
    }

    private static string NormalizeForMatch(string? s)
    {
        string value = (s ?? string.Empty).Trim().ToUpperInvariant().Replace('Ё', 'Е');
        if (value.Length == 0)
        {
            return string.Empty;
        }

        var chars = new List<char>(value.Length);
        foreach (char c in value)
        {
            if (char.IsLetterOrDigit(c))
            {
                chars.Add(c);
            }
        }

        return new string(chars.ToArray());
    }

    private static decimal? MinPositiveNullable(IEnumerable<decimal> values)
    {
        List<decimal> list = values.Where(v => v > 0m).ToList();
        if (list.Count == 0)
        {
            return null;
        }

        return list.Min();
    }
}
