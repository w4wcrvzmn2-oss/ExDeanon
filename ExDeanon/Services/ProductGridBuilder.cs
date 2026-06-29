using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using ExDeanon.Models;

namespace ExDeanon.Services;

public static class ProductGridBuilder
{
    public const int MaxFtpSlots = 8;

    public static IReadOnlyList<string> BuildFtpHeaderNames(DbfColumnSettings settings)
    {
        return settings.FtpPricelistSources
            .Where(s => s.IsEnabledForLoad)
            .Take(MaxFtpSlots)
            .Select(s =>
            {
                if (!string.IsNullOrWhiteSpace(s.DisplayName))
                {
                    return s.DisplayName.Trim();
                }

                if (s.IsLocalFileSource && !string.IsNullOrWhiteSpace(s.LocalDbfPath))
                {
                    string file = Path.GetFileNameWithoutExtension(s.LocalDbfPath.Trim());
                    if (!string.IsNullOrWhiteSpace(file))
                    {
                        return file;
                    }
                }

                return string.IsNullOrWhiteSpace(s.Host) ? "FTP" : s.Host.Trim();
            })
            .ToList();
    }

    public static IReadOnlyList<ProductGridRow> BuildRows(
        PricingReport report,
        IReadOnlyList<string> ftpHeaderOrder,
        bool useGlobalMarkup,
        DbfColumnSettings columnSettings)
    {
        List<ProductGridRow> list = [];

        foreach (PricingRow row in report.Rows)
        {
            decimal? fagotMin = MinDict(row.FagotPrices);

            decimal? recommended = ResolveRecommendedPrice(row, report, useGlobalMarkup);

            var gridRow = new ProductGridRow
            {
                ProductCode = row.ProductCode ?? string.Empty,
                TopPrice = ResolveTopPrice(row, columnSettings),
                ProductName = row.ProductName,
                Manufacturer = row.Manufacturer ?? string.Empty,
                Country = row.Country ?? string.Empty,
                RecommendedPrice = recommended,
                FagotPrice = fagotMin,
                FagotRub = "0.00"
            };

            FillFtpSlots(gridRow, row, ftpHeaderOrder, fagotMin);
            list.Add(gridRow);
        }

        return list;
    }

    /// <summary>«Топ · цена»: из прайса FTP с флагом «Фагот», иначе из локального DBF.</summary>
    private static decimal? ResolveTopPrice(PricingRow row, DbfColumnSettings columnSettings)
    {
        foreach (string? key in new[] { row.ProductName, row.ProductKey })
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                continue;
            }

            if (columnSettings.FagotFtpTopPriceByProductName.TryGetValue(key.Trim(), out decimal? v) &&
                v.HasValue &&
                v.Value > 0m)
            {
                return v.Value;
            }
        }

        return row.TopListPrice;
    }

    /// <summary>
    /// Возвращает рекомендуемую цену для строки — ту же, что отображается в колонке «Rec цена» грида.
    /// Используется в «Одобрить» для записи корректной цены в DBF.
    /// </summary>
    internal static decimal? GetRecommendedPrice(PricingRow row, PricingReport report)
        => ResolveRecommendedPrice(row, report, report.UseGlobalMarkupMode);

    private static decimal? ResolveRecommendedPrice(PricingRow row, PricingReport report, bool useGlobalMarkup)
    {
        if (useGlobalMarkup
            && report.GlobalSuggestedMarkupPercent.HasValue
            && row.SupplierUnitPrice.HasValue
            && row.SupplierUnitPrice.Value > 0m)
        {
            decimal g = report.GlobalSuggestedMarkupPercent.Value / 100m;
            decimal globalRecommended = row.SupplierUnitPrice.Value * (1m + g);

            // Защита от случаев, когда глобальная наценка даёт цену не ниже локально рассчитанной цели
            // (цель — минимальная внешняя цена конкурента/поставщика).
            if (row.FinalPrice.HasValue && row.FinalPrice.Value > 0m)
            {
                return Math.Min(globalRecommended, row.FinalPrice.Value);
            }

            return globalRecommended;
        }

        return row.FinalPrice;
    }

    private static void FillFtpSlots(ProductGridRow gridRow, PricingRow row, IReadOnlyList<string> ftpHeaderOrder, decimal? fagotMin)
    {
        for (int i = 0; i < ftpHeaderOrder.Count && i < MaxFtpSlots; i++)
        {
            string label = ftpHeaderOrder[i];
            decimal? ftpPrice = FindFtpPrice(row, label);
            string? rub = FormatRubDiff(fagotMin, ftpPrice);
            SetFtpSlot(gridRow, i, ftpPrice, rub);
        }
    }

    private static decimal? FindFtpPrice(PricingRow row, string headerLabel)
    {
        decimal? pick = TryMatchPriceListMap(row.FtpSupplierPrices, headerLabel);
        return pick ?? TryMatchPriceListMap(row.FagotPrices, headerLabel);
    }

    private static decimal? TryMatchPriceListMap(IReadOnlyDictionary<string, decimal?> map, string headerLabel)
    {
        foreach (KeyValuePair<string, decimal?> kv in map)
        {
            if (kv.Key.Equals(headerLabel, StringComparison.OrdinalIgnoreCase))
            {
                return kv.Value;
            }

            int colon = kv.Key.IndexOf(':');
            if (colon > 0)
            {
                string prefix = kv.Key[..colon];
                if (prefix.Equals(headerLabel, StringComparison.OrdinalIgnoreCase))
                {
                    return kv.Value;
                }
            }
        }

        return null;
    }

    private static string? FormatRubDiff(decimal? fagotMin, decimal? ftpPrice)
    {
        if (!fagotMin.HasValue || !ftpPrice.HasValue)
        {
            return null;
        }

        decimal d = fagotMin.Value - ftpPrice.Value;
        return d.ToString("0.00", CultureInfo.InvariantCulture);
    }

    private static void SetFtpSlot(ProductGridRow r, int index, decimal? price, string? rub)
    {
        switch (index)
        {
            case 0: r.Ftp0Price = price; r.Ftp0Rub = rub; break;
            case 1: r.Ftp1Price = price; r.Ftp1Rub = rub; break;
            case 2: r.Ftp2Price = price; r.Ftp2Rub = rub; break;
            case 3: r.Ftp3Price = price; r.Ftp3Rub = rub; break;
            case 4: r.Ftp4Price = price; r.Ftp4Rub = rub; break;
            case 5: r.Ftp5Price = price; r.Ftp5Rub = rub; break;
            case 6: r.Ftp6Price = price; r.Ftp6Rub = rub; break;
            case 7: r.Ftp7Price = price; r.Ftp7Rub = rub; break;
        }
    }

    private static decimal? MinDict(Dictionary<string, decimal?> map)
    {
        List<decimal> list = map.Values.Where(v => v.HasValue).Select(v => v!.Value).Where(v => v > 0m).ToList();
        return list.Count == 0 ? null : list.Min();
    }
}
