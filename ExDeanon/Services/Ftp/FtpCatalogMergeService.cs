using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ExDeanon.Models;
using ExDeanon.Services;
using FluentFTP;
using NDbfReader;

namespace ExDeanon.Services.Ftp;

public sealed class FtpCatalogMergeService : IFtpCatalogMergeService
{
    public async Task<IReadOnlyList<PriceRecord>> MergeAsync(
        DbfColumnSettings settings,
        IProgress<string>? progress,
        CancellationToken cancellationToken = default)
    {
        settings.FtpUnifiedPrepList.Clear();
        settings.FagotFtpTopPriceByProductName.Clear();
        var aggregate = new Dictionary<string, MergedPrepItem>(StringComparer.OrdinalIgnoreCase);
        var ftpPriceRecords = new List<PriceRecord>();

        foreach (FtpPricelistSource s in settings.FtpPricelistSources)
        {
            ResetMergeUi(s);
        }

        foreach (FtpPricelistSource src in settings.FtpPricelistSources)
        {
            if (!src.IsEnabledForLoad)
            {
                string skip = $"{FtpPriceListLabel(src)}: пропущен (галочка снята).";
                progress?.Report(skip);
                SetMergeUi(src, HintAccent.None, "Пропущен (галочка снята).");
                continue;
            }

            if (src.IsLocalFileSource)
            {
                if (string.IsNullOrWhiteSpace(src.LocalDbfPath))
                {
                    string msg = $"Пропуск «{FtpPriceListLabel(src)}»: не указан путь к локальному DBF.";
                    progress?.Report(msg);
                    SetMergeUi(src, HintAccent.Warning, msg);
                    continue;
                }
            }
            else if (string.IsNullOrWhiteSpace(src.Host))
            {
                string msg = $"Пропуск «{src.DisplayName}»: не указан хост FTP.";
                progress?.Report(msg);
                SetMergeUi(src, HintAccent.Warning, msg);
                continue;
            }

            string label = FtpPriceListLabel(src);
            string? localPath = null;
            bool deleteTempFile = false;
            try
            {
                progress?.Report(src.IsLocalFileSource ? $"{label}: чтение локального файла…" : $"{label}: загрузка…");
                localPath = await ResolveDbfPathAsync(src, cancellationToken);
                deleteTempFile = true;
                if (string.IsNullOrEmpty(localPath) || !File.Exists(localPath))
                {
                    string msg = src.IsLocalFileSource
                        ? $"{label}: файл не найден по пути «{src.LocalDbfPath}»."
                        : $"{label}: не удалось скачать файл.";
                    progress?.Report(msg);
                    SetMergeUi(src, HintAccent.Error, msg);
                    continue;
                }

                List<CatalogRow> rows = ReadCatalogFromDbf(localPath, src, progress, label);
                int before = ftpPriceRecords.Count;
                foreach (CatalogRow row in rows)
                {
                    MergeRow(aggregate, row);
                    AppendPricingRecordsFromCatalogRow(ftpPriceRecords, row, label, src);
                }
                int addedForPricing = ftpPriceRecords.Count - before;

                src.LastMergeRowCount = rows.Count;
                src.LastMergePricesAdded = addedForPricing;

                if (src.IsFagotTopPriceSource)
                {
                    foreach (CatalogRow row in rows)
                    {
                        string nk = row.Name.Trim();
                        if (string.IsNullOrEmpty(nk) || !row.TopNumeric.HasValue)
                        {
                            continue;
                        }

                        settings.FagotFtpTopPriceByProductName[nk] = row.TopNumeric;
                    }

                    progress?.Report($"{label}: цены «Топ» для основной таблицы — {rows.Count(r => r.TopNumeric.HasValue)} строк.");
                }

                progress?.Report($"{label}: строк {rows.Count}, в расчёт цен добавлено {addedForPricing}.");

                if (rows.Count == 0)
                {
                    SetMergeUi(
                        src,
                        HintAccent.Warning,
                        $"Прайс без строк с наименованием или нет колонки «{src.FtpProductNameColumn.Trim()}».");
                }
                else if (addedForPricing == 0)
                {
                    SetMergeUi(
                        src,
                        HintAccent.Warning,
                        $"Строк: {rows.Count}, цен для расчёта: 0. Проверьте колонки «Цена», «Цены» или «Топ».");
                }
                else
                {
                    SetMergeUi(
                        src,
                        HintAccent.Ok,
                        $"Готово. Строк {rows.Count}, цен добавлено {addedForPricing}.");
                }
            }
            catch (Exception ex)
            {
                string msg = $"{label}: ошибка — {ex.Message}";
                progress?.Report(msg);
                SetMergeUi(src, HintAccent.Error, $"Ошибка: {ex.Message}");
            }
            finally
            {
                if (deleteTempFile && !string.IsNullOrEmpty(localPath))
                {
                    try
                    {
                        File.Delete(localPath);
                    }
                    catch
                    {
                        // ignore
                    }
                }
            }
        }

        foreach (MergedPrepItem item in aggregate.Values.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
        {
            settings.FtpUnifiedPrepList.Add(item);
        }

        progress?.Report($"Сводный список: {settings.FtpUnifiedPrepList.Count} наименований.");
        progress?.Report($"Записей цен с FTP для расчёта: {ftpPriceRecords.Count}.");
        return ftpPriceRecords;
    }

    /// <summary>Та же подпись, что <see cref="ProductGridBuilder.BuildFtpHeaderNames"/> — для ключей в ценообразовании.</summary>
    private static string FtpPriceListLabel(FtpPricelistSource src) =>
        PricingCatalogValidation.FtpSourceDisplayName(src);

    /// <summary>
    /// Прайс с отметкой «Фагот (Топ)» — наши цены (<see cref="PriceSourceType.Fagot"/>), иначе внешний поставщик.
    /// </summary>
    private static void AppendPricingRecordsFromCatalogRow(
        List<PriceRecord> sink,
        CatalogRow row,
        string priceListLabel,
        FtpPricelistSource src)
    {
        string name = row.Name.Trim();
        if (string.IsNullOrEmpty(name))
        {
            return;
        }

        string? code = string.IsNullOrWhiteSpace(row.Code) ? null : row.Code.Trim();
        string productKey = ProductKeyHelper.FromCodeOrName(code, name);

        if (src.IsFagotTopPriceSource)
        {
            decimal? fagotPrice = row.ResolvedSupplierPrice is > 0m ? row.ResolvedSupplierPrice : null;
            fagotPrice ??= row.TopNumeric is > 0m ? row.TopNumeric : null;
            if (!fagotPrice.HasValue || fagotPrice.Value <= 0m)
            {
                return;
            }

            sink.Add(new PriceRecord
            {
                ProductName = name,
                ProductKey = productKey,
                ProductCode = code,
                Manufacturer = row.Manufacturer,
                Country = row.Country,
                TopListPrice = row.TopNumeric,
                Price = fagotPrice.Value,
                PriceListName = priceListLabel,
                SourceType = PriceSourceType.Fagot,
                SupplierUnitPrice = row.SupplierUnitNumeric,
                Ean13 = row.Ean13
            });
            return;
        }

        if (!row.ResolvedSupplierPrice.HasValue || row.ResolvedSupplierPrice.Value <= 0m)
        {
            return;
        }

        sink.Add(new PriceRecord
        {
            ProductName = name,
            ProductKey = productKey,
            ProductCode = code,
            Manufacturer = row.Manufacturer,
            Country = row.Country,
            TopListPrice = row.TopNumeric,
            Price = row.ResolvedSupplierPrice.Value,
            PriceListName = priceListLabel,
            SourceType = PriceSourceType.FtpSupplier,
            SupplierUnitPrice = row.SupplierUnitNumeric,
            Ean13 = row.Ean13
        });
    }

    private static void MergeRow(Dictionary<string, MergedPrepItem> aggregate, CatalogRow row)
    {
        string key = row.Name.Trim();
        if (string.IsNullOrEmpty(key))
        {
            return;
        }

        if (!aggregate.TryGetValue(key, out MergedPrepItem? item))
        {
            aggregate[key] = new MergedPrepItem
            {
                Name = row.Name.Trim(),
                Code = row.Code ?? string.Empty,
                Manufacturer = row.Manufacturer ?? string.Empty,
                Country = row.Country ?? string.Empty,
                TopPrice = row.TopPrice ?? string.Empty,
                TradePrice = row.TradePrice ?? string.Empty
            };
            return;
        }

        if (string.IsNullOrWhiteSpace(item.Code) && !string.IsNullOrWhiteSpace(row.Code))
        {
            item.Code = row.Code!.Trim();
        }

        if (string.IsNullOrWhiteSpace(item.Manufacturer) && !string.IsNullOrWhiteSpace(row.Manufacturer))
        {
            item.Manufacturer = row.Manufacturer!.Trim();
        }

        if (string.IsNullOrWhiteSpace(item.Country) && !string.IsNullOrWhiteSpace(row.Country))
        {
            item.Country = row.Country!.Trim();
        }

        if (string.IsNullOrWhiteSpace(item.TopPrice) && !string.IsNullOrWhiteSpace(row.TopPrice))
        {
            item.TopPrice = row.TopPrice!.Trim();
        }

        if (string.IsNullOrWhiteSpace(item.TradePrice) && !string.IsNullOrWhiteSpace(row.TradePrice))
        {
            item.TradePrice = row.TradePrice!.Trim();
        }
    }

    private static async Task<string?> ResolveDbfPathAsync(FtpPricelistSource src, CancellationToken ct)
    {
        if (src.IsLocalFileSource)
        {
            string p = (src.LocalDbfPath ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(p) || !File.Exists(p))
            {
                return null;
            }

            // Local/network DBF may be locked by sync/service process: read via temp snapshot.
            string safeName = Path.GetFileName(p);
            if (string.IsNullOrWhiteSpace(safeName))
            {
                safeName = "price.dbf";
            }

            string tempPath = Path.Combine(Path.GetTempPath(), $"exdeanon_local_{Guid.NewGuid():N}_{safeName}");
            await using FileStream source = new FileStream(
                p,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            await using FileStream target = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None);
            await source.CopyToAsync(target, 81920, ct);
            return tempPath;
        }

        return await DownloadToTempAsync(src, ct);
    }

    private static async Task<string?> DownloadToTempAsync(FtpPricelistSource src, CancellationToken ct)
    {
        int port = (int)decimal.Clamp(src.Port, 1, 65535);
        var client = new AsyncFtpClient(src.Host.Trim(), src.UserName ?? string.Empty, src.Password ?? string.Empty, port);
        client.Config.DataConnectionType = src.UsePassive ? FtpDataConnectionType.AutoPassive : FtpDataConnectionType.AutoActive;
        if (src.UseFtps)
        {
            client.Config.EncryptionMode = FtpEncryptionMode.Explicit;
            client.Config.ValidateAnyCertificate = true;
        }

        await using (client)
        {
            await client.Connect(ct);
            string remotePath = CombineRemotePath(src.RemoteDirectory, src.RemoteFileName);
            string safeName = Path.GetFileName(src.RemoteFileName.Trim());
            if (string.IsNullOrEmpty(safeName))
            {
                safeName = "price.dbf";
            }

            string tempPath = Path.Combine(Path.GetTempPath(), $"exdeanon_ftp_{Guid.NewGuid():N}_{safeName}");
            FtpStatus status = await client.DownloadFile(tempPath, remotePath, FtpLocalExists.Overwrite, token: ct);
            return status == FtpStatus.Success ? tempPath : null;
        }
    }

    private static string CombineRemotePath(string? directory, string fileName)
    {
        string d = string.IsNullOrWhiteSpace(directory) ? "/" : directory.Trim();
        if (!d.EndsWith('/'))
        {
            d += "/";
        }

        string f = fileName.Trim().TrimStart('/');
        return d + f;
    }

    private static List<CatalogRow> ReadCatalogFromDbf(
        string fullPath,
        FtpPricelistSource src,
        IProgress<string>? progress,
        string label)
    {
        var list = new List<CatalogRow>();
        string nameCol = src.FtpProductNameColumn.Trim();
        if (string.IsNullOrEmpty(nameCol))
        {
            progress?.Report($"{label}: не задана колонка наименования.");
            return list;
        }

        Encoding enc = FtpEncodingHelper.GetEncoding(src.EncodingOption);
        using Table table = Table.Open(fullPath);
        Reader reader = table.OpenReader(enc);

        if (!HasColumn(table, nameCol))
        {
            progress?.Report($"{label}: в DBF нет колонки «{nameCol}».");
            return list;
        }

        string? codeCol = TrimOrNull(src.FtpProductCodeColumn);
        string? mfrCol = TrimOrNull(src.FtpManufacturerColumn);
        string? countryCol = TrimOrNull(src.FtpCountryColumn);
        string? topCol = TrimOrNull(src.FtpTopPriceColumn);
        string? ean13Col = HasColumn(table, "EAN13") ? "EAN13" : null;
        string? tradeCol = TrimOrNull(src.FtpTradePriceColumn);
        string? supplierUnitCol = TrimOrNull(src.FtpSupplierPriceColumn);
        decimal legacyAdj = src.SourcePriceAdjustmentPercent;
        decimal adjustmentPercent =
            ParseSourceAdjustmentPercent(src.SourcePriceAdjustmentInput, src.SourcePriceAdjustmentPercent);
        src.SourcePriceAdjustmentPercent = adjustmentPercent;

        string allCols = string.Join(", ", table.Columns.Select(c => c.Name));
        progress?.Report($"{label}: колонки DBF → {allCols}");
        progress?.Report(
            $"{label}: настройки — наим.=«{nameCol}» торг.=«{tradeCol ?? "-"}» " +
            $"цены=«{src.FtpPriceColumnsInput ?? "-"}» топ=«{topCol ?? "-"}» " +
            $"корр.ввод=«{src.SourcePriceAdjustmentInput ?? ""}» legacy={legacyAdj:0.##} итого={adjustmentPercent:0.##}%");

        int diagCount = 0;
        while (reader.Read())
        {
            string name = Convert.ToString(reader.GetValue(nameCol))?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            decimal? topN = ReadOptionalDecimalValue(table, reader, topCol);
            decimal? tradeN = ReadOptionalDecimalValue(table, reader, tradeCol);
            decimal? colPreferred = ReadFirstPositiveFromPriceColumns(table, reader, src.FtpPriceColumnsInput);
            decimal? resolved = tradeN is > 0m ? tradeN : null;
            resolved ??= colPreferred is > 0m ? colPreferred : null;
            resolved ??= topN is > 0m ? topN : null;
            resolved = ApplySourcePercentAdjustment(resolved, adjustmentPercent);
            decimal? supplierUnit = ReadOptionalDecimalValue(table, reader, supplierUnitCol);

            if (diagCount < 3)
            {
                string rawTrade = tradeCol != null && HasColumn(table, tradeCol)
                    ? (Convert.ToString(reader.GetValue(tradeCol)) ?? "null")
                    : "-";
                string firstPriceCol = (src.FtpPriceColumnsInput ?? string.Empty)
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .FirstOrDefault() ?? "-";
                string rawPref = firstPriceCol != "-" && HasColumn(table, firstPriceCol)
                    ? (Convert.ToString(reader.GetValue(firstPriceCol)) ?? "null")
                    : "-";
                progress?.Report(
                    $"{label} [диагностика #{diagCount + 1}]: «{name}» → " +
                    $"raw_торг=«{rawTrade}» raw_цена=«{rawPref}» | " +
                    $"торг={tradeN?.ToString("0.##") ?? "—"} " +
                    $"цены={colPreferred?.ToString("0.##") ?? "—"} " +
                    $"топ={topN?.ToString("0.##") ?? "—"} " +
                    $"итого={resolved?.ToString("0.##") ?? "—"}");
                diagCount++;
            }

            list.Add(new CatalogRow
            {
                Name = name,
                Code = ReadOptionalString(table, reader, codeCol),
                Manufacturer = ReadOptionalString(table, reader, mfrCol),
                Country = ReadOptionalString(table, reader, countryCol),
                TopPrice = ReadOptionalDecimalString(table, reader, topCol),
                TopNumeric = topN,
                TradePrice = FormatNullableDecimal(resolved),
                ResolvedSupplierPrice = resolved,
                SupplierUnitNumeric = supplierUnit is > 0m ? supplierUnit : null,
                Ean13 = ReadOptionalString(table, reader, ean13Col)
            });
        }

        return list;
    }

    private static string? TrimOrNull(string? s) =>
        string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static decimal ParseSourceAdjustmentPercent(string? input, decimal legacyPercent)
    {
        string s = (input ?? string.Empty).Trim();
        if (s.Length == 0)
        {
            return legacyPercent;
        }

        s = s.Replace('−', '-').Replace(" ", string.Empty, StringComparison.Ordinal);

        if (s == "&" || s == "-")
        {
            return -7m;
        }

        if (s.EndsWith("%", StringComparison.Ordinal))
        {
            s = s[..^1].Trim();
        }

        if (decimal.TryParse(s, NumberStyles.Any, CultureInfo.GetCultureInfo("ru-RU"), out decimal v) ||
            decimal.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out v))
        {
            // Бизнес-правило: число без знака трактуем как скидку (минус процент).
            // Примеры: "7" => -7, "+7" => +7, "-7" => -7.
            bool explicitSign = s.StartsWith('+') || s.StartsWith('-');
            return explicitSign ? v : -v;
        }

        return legacyPercent;
    }

    private static decimal? ApplySourcePercentAdjustment(decimal? value, decimal percent)
    {
        if (!value.HasValue || value.Value <= 0m || percent == 0m)
        {
            return value;
        }

        decimal factor = 1m + (percent / 100m);
        decimal adjusted = value.Value * factor;
        if (adjusted <= 0m)
        {
            return null;
        }

        // Для цен поставщика используем "консервативное" усечение до 2 знаков:
        // без округления вверх (иначе в пограничных значениях скидка визуально "теряется").
        return decimal.Truncate(adjusted * 100m) / 100m;
    }

    private static string? FormatNullableDecimal(decimal? value)
    {
        if (!value.HasValue)
        {
            return null;
        }

        return value.Value.ToString("0.##", CultureInfo.InvariantCulture);
    }

    private static bool HasColumn(Table table, string columnName) =>
        table.Columns.Any(c => c.Name.Equals(columnName, StringComparison.OrdinalIgnoreCase));

    private static string? ReadOptionalString(Table table, Reader reader, string? columnName)
    {
        if (string.IsNullOrEmpty(columnName) || !HasColumn(table, columnName))
        {
            return null;
        }

        string? v = Convert.ToString(reader.GetValue(columnName))?.Trim();
        return string.IsNullOrEmpty(v) ? null : v;
    }

    private static string? ReadOptionalDecimalString(Table table, Reader reader, string? columnName)
    {
        if (string.IsNullOrEmpty(columnName) || !HasColumn(table, columnName))
        {
            return null;
        }

        object? raw = reader.GetValue(columnName);
        if (raw is null)
        {
            return null;
        }

        if (raw is decimal d)
        {
            return d.ToString("0.##", CultureInfo.InvariantCulture);
        }

        if (raw is double db)
        {
            return ((decimal)db).ToString("0.##", CultureInfo.InvariantCulture);
        }

        if (raw is float f)
        {
            return ((decimal)f).ToString("0.##", CultureInfo.InvariantCulture);
        }

        string text = Convert.ToString(raw)?.Trim() ?? string.Empty;
        text = text
            .Replace("р.", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("р", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace(" ", string.Empty);
        if (decimal.TryParse(text, NumberStyles.Any, CultureInfo.GetCultureInfo("ru-RU"), out decimal v2) ||
            decimal.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out v2))
        {
            return v2.ToString("0.##", CultureInfo.InvariantCulture);
        }

        return null;
    }

    private static decimal? ReadFirstPositiveFromPriceColumns(Table table, Reader reader, string? columnsInput)
    {
        if (string.IsNullOrWhiteSpace(columnsInput))
        {
            return null;
        }

        string[] parts = columnsInput.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (string col in parts)
        {
            if (string.IsNullOrWhiteSpace(col))
            {
                continue;
            }

            decimal? v = ReadOptionalDecimalValue(table, reader, col);
            if (!v.HasValue || v.Value <= 0m)
            {
                continue;
            }

            // Порядок колонок задаёт пользователь в Справке: берём первую валидную цену.
            return v.Value;
        }

        return null;
    }

    private static decimal? ReadOptionalDecimalValue(Table table, Reader reader, string? columnName)
    {
        if (string.IsNullOrEmpty(columnName) || !HasColumn(table, columnName))
        {
            return null;
        }

        object? raw = reader.GetValue(columnName);
        if (raw is null)
        {
            return null;
        }

        if (raw is decimal d)
        {
            return d;
        }

        if (raw is double db)
        {
            return (decimal)db;
        }

        if (raw is float f)
        {
            return (decimal)f;
        }

        string text = Convert.ToString(raw)?.Trim() ?? string.Empty;
        text = text
            .Replace("р.", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("р", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace(" ", string.Empty);
        if (decimal.TryParse(text, NumberStyles.Any, CultureInfo.GetCultureInfo("ru-RU"), out decimal v2) ||
            decimal.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out v2))
        {
            return v2;
        }

        return null;
    }

    private static void ResetMergeUi(FtpPricelistSource s)
    {
        s.MergeAccent = HintAccent.None;
        s.MergeBanner = string.Empty;
        s.LastMergeRowCount = null;
        s.LastMergePricesAdded = null;
        PricingCatalogValidation.RefreshCardBorder(s);
    }

    private static void SetMergeUi(FtpPricelistSource s, HintAccent accent, string banner)
    {
        s.MergeAccent = accent;
        s.MergeBanner = banner;
        PricingCatalogValidation.RefreshCardBorder(s);
    }

    private sealed class CatalogRow
    {
        public string Name { get; init; } = "";
        public string? Code { get; init; }
        public string? Manufacturer { get; init; }
        public string? Country { get; init; }
        public string? TopPrice { get; init; }
        public decimal? TopNumeric { get; init; }
        public string? TradePrice { get; init; }
        public decimal? ResolvedSupplierPrice { get; init; }
        public decimal? SupplierUnitNumeric { get; init; }
        public string? Ean13 { get; init; }
    }
}
