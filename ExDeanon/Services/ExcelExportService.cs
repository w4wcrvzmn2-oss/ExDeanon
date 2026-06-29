using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using ClosedXML.Excel;
using ExDeanon.Models;

namespace ExDeanon.Services;

public sealed class ExcelExportService : IExcelExportService
{
    public async Task<string?> SaveReportAsync(Window owner, PricingReport report)
    {
        IStorageFile? targetFile = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Сохранить отчёт",
            SuggestedFileName = $"pricing_report_{DateTime.Now:yyyyMMdd_HHmm}.xlsx",
            FileTypeChoices =
            [
                new FilePickerFileType("Excel file")
                {
                    Patterns = ["*.xlsx"]
                }
            ]
        });

        if (targetFile is null)
        {
            return null;
        }

        string? path = targetFile.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        using var workbook = new XLWorkbook();
        IXLWorksheet sheet = workbook.Worksheets.Add("Pricing");

        int column = 1;
        sheet.Cell(1, column++).Value = "Код";
        sheet.Cell(1, column++).Value = "Наименование";
        sheet.Cell(1, column++).Value = "Производитель";
        sheet.Cell(1, column++).Value = "Страна";
        sheet.Cell(1, column++).Value = "Топ · цена";

        foreach (string c in report.FagotColumns)
        {
            sheet.Cell(1, column++).Value = $"Фагот: {c}";
        }

        foreach (string c in report.FtpSupplierColumns)
        {
            sheet.Cell(1, column++).Value = $"FTP: {c}";
        }

        foreach (string c in report.CompetitorColumns)
        {
            sheet.Cell(1, column++).Value = $"Конкурент: {c}";
        }

        sheet.Cell(1, column++).Value = "Закуп";
        sheet.Cell(1, column++).Value = "Наценка % (к итогу)";
        sheet.Cell(1, column++).Value = "% расчёта";
        sheet.Cell(1, column).Value = "Итоговая цена";

        int totalColumns = 5 + report.FagotColumns.Count +
                           report.FtpSupplierColumns.Count + report.CompetitorColumns.Count + 4;

        int dataStartRow = 2;
        if (report.UseGlobalMarkupMode && report.GlobalSuggestedMarkupPercent.HasValue)
        {
            string globalText =
                $"Общая наценка (рекомендация): {report.GlobalSuggestedMarkupPercent.Value.ToString("0.##", CultureInfo.InvariantCulture)}% от закупа — при одной такой наценке по всем строкам с конкурентами цена не выше целевой.";
            IXLRange banner = sheet.Range(2, 1, 2, totalColumns);
            banner.Merge();
            banner.Value = globalText;
            dataStartRow = 3;
        }

        int rowIndex = dataStartRow;
        foreach (PricingRow row in report.Rows)
        {
            int currentColumn = 1;
            sheet.Cell(rowIndex, currentColumn++).Value = row.ProductCode ?? string.Empty;
            sheet.Cell(rowIndex, currentColumn++).Value = row.ProductName;
            sheet.Cell(rowIndex, currentColumn++).Value = row.Manufacturer ?? string.Empty;
            sheet.Cell(rowIndex, currentColumn++).Value = row.Country ?? string.Empty;
            sheet.Cell(rowIndex, currentColumn++).Value = row.TopListPrice?.ToString("0.##", CultureInfo.InvariantCulture) ?? string.Empty;

            foreach (string fc in report.FagotColumns)
            {
                row.FagotPrices.TryGetValue(fc, out decimal? p);
                sheet.Cell(rowIndex, currentColumn++).Value = p?.ToString("0.##", CultureInfo.InvariantCulture) ?? string.Empty;
            }

            foreach (string fc in report.FtpSupplierColumns)
            {
                row.FtpSupplierPrices.TryGetValue(fc, out decimal? p);
                sheet.Cell(rowIndex, currentColumn++).Value = p?.ToString("0.##", CultureInfo.InvariantCulture) ?? string.Empty;
            }

            foreach (string cc in report.CompetitorColumns)
            {
                row.CompetitorPrices.TryGetValue(cc, out decimal? p);
                sheet.Cell(rowIndex, currentColumn++).Value = p?.ToString("0.##", CultureInfo.InvariantCulture) ?? string.Empty;
            }

            sheet.Cell(rowIndex, currentColumn++).Value = row.SupplierUnitPrice?.ToString("0.##", CultureInfo.InvariantCulture) ?? string.Empty;
            sheet.Cell(rowIndex, currentColumn++).Value = row.SuggestedMarkupPercent?.ToString("0.##", CultureInfo.InvariantCulture) ?? string.Empty;
            sheet.Cell(rowIndex, currentColumn++).Value = row.AppliedPercent?.ToString("0.##", CultureInfo.InvariantCulture) ?? string.Empty;
            sheet.Cell(rowIndex, currentColumn).Value = row.FinalPrice?.ToString("0.##", CultureInfo.InvariantCulture) ?? string.Empty;
            rowIndex++;
        }

        sheet.Columns().AdjustToContents();
        workbook.SaveAs(path);
        return path;
    }

    public Task<FagotUpdateResult> ApplyFagotSupplementInPlaceAsync(
        string sourceDbfPath,
        IReadOnlyList<string> priceColumns,
        string productNameColumn,
        string? productCodeColumn,
        int dbfCodePage,
        IReadOnlyList<PricingRow> reportRows,
        Func<PricingRow, decimal?>? priceSelector = null,
        string? destinationPath = null)
    {
        if (!File.Exists(sourceDbfPath))
        {
            return Task.FromResult(new FagotUpdateResult(false, null, 0, 0, "Исходный DBF не найден."));
        }

        Func<PricingRow, decimal?> getPrice = priceSelector ?? (r => r.FinalPrice);
        Dictionary<string, decimal> byKey = BuildRecommendationByKey(reportRows, getPrice);
        Dictionary<string, decimal> byCode = BuildRecommendationByCode(reportRows, getPrice);
        Dictionary<string, decimal> byName = BuildRecommendationByName(reportRows, getPrice);

        // Пусто или совпадает с исходником — запись на месте. Иначе — в указанный файл
        // (исходник не трогаем). Бэкап не создаём в любом случае.
        bool inPlace = string.IsNullOrWhiteSpace(destinationPath) ||
            string.Equals(Path.GetFullPath(destinationPath), Path.GetFullPath(sourceDbfPath), StringComparison.OrdinalIgnoreCase);
        string finalDest = inPlace ? sourceDbfPath : destinationPath!;
        string tempPath = Path.Combine(Path.GetTempPath(), $"exdeanon_fagot_update_{Guid.NewGuid():N}.dbf");
        int totalRows = 0;
        int updatedRows = 0;

        try
        {
            byte[] data = ReadAllBytesShared(sourceDbfPath);

            if (data.Length < 32)
            {
                return Task.FromResult(new FagotUpdateResult(false, null, 0, 0, "Некорректный DBF: слишком короткий файл."));
            }

            int recordCount = ReadInt32LE(data, 4);
            int headerLength = ReadInt16LE(data, 8);
            int recordLength = ReadInt16LE(data, 10);
            if (recordCount < 0 || headerLength <= 0 || recordLength <= 1)
            {
                return Task.FromResult(new FagotUpdateResult(false, null, 0, 0, "Некорректный заголовок DBF."));
            }

            List<DbfFieldDescriptor> fields = ReadFieldDescriptors(data, headerLength);
            DbfFieldDescriptor? nameField = FindField(fields, productNameColumn);
            DbfFieldDescriptor? codeField = string.IsNullOrWhiteSpace(productCodeColumn)
                ? null
                : FindField(fields, productCodeColumn);
            List<DbfFieldDescriptor> priceFields = priceColumns
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => FindField(fields, x))
                .Where(x => x.HasValue)
                .Select(x => x!.Value)
                .DistinctBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (nameField is null || priceFields.Count == 0)
            {
                return Task.FromResult(new FagotUpdateResult(false, null, 0, 0, "Не найдена колонка имени или цены в DBF."));
            }

            Encoding enc;
            try
            {
                enc = Encoding.GetEncoding(dbfCodePage);
            }
            catch
            {
                enc = Encoding.GetEncoding(866);
            }
            List<Encoding> candidateEncodings = BuildCandidateEncodings(dbfCodePage);
            for (int i = 0; i < recordCount; i++)
            {
                int recPos = headerLength + (i * recordLength);
                if (recPos < 0 || recPos + recordLength > data.Length)
                {
                    break;
                }

                byte deleted = data[recPos];
                if (deleted == (byte)'*')
                {
                    continue;
                }

                totalRows++;
                decimal? newPrice = ResolveRecommendedPriceForRecord(
                    data,
                    recPos,
                    nameField.Value,
                    codeField,
                    candidateEncodings,
                    byKey,
                    byCode,
                    byName);

                if (newPrice.HasValue && newPrice.Value > 0m)
                {
                    bool changed = false;
                    foreach (DbfFieldDescriptor priceField in priceFields)
                    {
                        if (TryWriteNumericField(data, recPos, priceField, newPrice.Value, enc))
                        {
                            changed = true;
                        }
                    }

                    if (changed)
                    {
                        updatedRows++;
                    }
                }
            }

            using (FileStream output = File.Open(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                output.Write(data, 0, data.Length);
            }

            if (!inPlace)
            {
                string? destDir = Path.GetDirectoryName(finalDest);
                if (!string.IsNullOrEmpty(destDir))
                {
                    Directory.CreateDirectory(destDir);
                }
            }

            File.Copy(tempPath, finalDest, overwrite: true);
            return Task.FromResult(new FagotUpdateResult(true, null, totalRows, updatedRows));
        }
        catch (Exception ex)
        {
            return Task.FromResult(new FagotUpdateResult(false, null, totalRows, updatedRows, ex.Message));
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                try
                {
                    File.Delete(tempPath);
                }
                catch
                {
                    // ignore
                }
            }
        }
    }

    private readonly struct DbfFieldDescriptor
    {
        public string Name { get; init; }
        public char Type { get; init; }
        public int Offset { get; init; }
        public int Length { get; init; }
        public int Decimals { get; init; }
    }

    private static int ReadInt16LE(byte[] data, int offset) =>
        data[offset] | (data[offset + 1] << 8);

    private static int ReadInt32LE(byte[] data, int offset) =>
        data[offset] | (data[offset + 1] << 8) | (data[offset + 2] << 16) | (data[offset + 3] << 24);

    private static List<DbfFieldDescriptor> ReadFieldDescriptors(byte[] data, int headerLength)
    {
        var fields = new List<DbfFieldDescriptor>();
        int pos = 32;
        int computedOffset = 1; // байт 0 каждой записи — флаг удаления
        while (pos + 32 <= data.Length && pos < headerLength)
        {
            if (data[pos] == 0x0D)
            {
                break;
            }

            string name = Encoding.ASCII.GetString(data, pos, 11).TrimEnd('\0', ' ');
            char type = (char)data[pos + 11];
            int length = data[pos + 16];
            int decimals = data[pos + 17];
            fields.Add(new DbfFieldDescriptor
            {
                Name = name,
                Type = type,
                Offset = computedOffset,
                Length = length,
                Decimals = decimals
            });

            computedOffset += length;
            pos += 32;
        }

        return fields;
    }

    private static DbfFieldDescriptor? FindField(IReadOnlyList<DbfFieldDescriptor> fields, string columnName)
    {
        for (int i = 0; i < fields.Count; i++)
        {
            if (fields[i].Name.Equals(columnName.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return fields[i];
            }
        }

        return null;
    }

    private static string ReadFieldText(byte[] data, int recPos, DbfFieldDescriptor field, Encoding enc)
    {
        int abs = recPos + field.Offset;
        if (abs < 0 || abs + field.Length > data.Length || field.Length <= 0)
        {
            return string.Empty;
        }

        return enc.GetString(data, abs, field.Length).Trim().Trim('\0');
    }

    private static bool TryWriteNumericField(byte[] data, int recPos, DbfFieldDescriptor field, decimal value, Encoding enc)
    {
        int abs = recPos + field.Offset;
        if (abs < 0 || abs + field.Length > data.Length || field.Length <= 0)
        {
            return false;
        }

        bool numericType = field.Type is 'N' or 'F' or 'B' or 'Y' or 'I' or 'O';
        int decimals = numericType ? Math.Clamp(field.Decimals, 0, 6) : 2;

        string? raw = null;
        for (int d = decimals; d >= 0; d--)
        {
            decimal rounded = Math.Round(value, d, MidpointRounding.AwayFromZero);
            string fmt = d > 0 ? $"F{d}" : "F0";
            string candidate = rounded.ToString(fmt, CultureInfo.InvariantCulture);
            if (candidate.Length <= field.Length)
            {
                raw = candidate;
                break;
            }
        }

        if (raw is null)
        {
            // Последний шанс: целое значение без дробной части.
            decimal rounded = Math.Round(value, 0, MidpointRounding.AwayFromZero);
            string candidate = rounded.ToString("F0", CultureInfo.InvariantCulture);
            if (candidate.Length <= field.Length)
            {
                raw = candidate;
            }
        }

        if (raw is null)
        {
            return false;
        }

        string padded = raw.PadLeft(field.Length, ' ');
        byte[] bytes = enc.GetBytes(padded);
        if (bytes.Length != field.Length)
        {
            byte[] fallback = Encoding.ASCII.GetBytes(padded);
            if (fallback.Length != field.Length)
            {
                return false;
            }

            bytes = fallback;
        }

        Buffer.BlockCopy(bytes, 0, data, abs, field.Length);
        return true;
    }

    private static decimal? ResolveRecommendedPriceForRecord(
        byte[] data,
        int recPos,
        DbfFieldDescriptor nameField,
        DbfFieldDescriptor? codeField,
        IReadOnlyList<Encoding> encodings,
        IReadOnlyDictionary<string, decimal> byKey,
        IReadOnlyDictionary<string, decimal> byCode,
        IReadOnlyDictionary<string, decimal> byName)
    {
        for (int i = 0; i < encodings.Count; i++)
        {
            Encoding enc = encodings[i];
            string name = ReadFieldText(data, recPos, nameField, enc);
            string? code = codeField.HasValue ? ReadFieldText(data, recPos, codeField.Value, enc) : null;
            string key = ProductKeyHelper.FromCodeOrName(code, name);
            if (byKey.TryGetValue(key, out decimal byExact))
            {
                return byExact;
            }

            string normalizedCode = NormalizeCodeForMatch(code);
            if (normalizedCode.Length > 0 && byCode.TryGetValue(normalizedCode, out decimal byCodePrice))
            {
                return byCodePrice;
            }

            string normalizedName = NormalizeNameForMatch(name);
            if (normalizedName.Length > 0 && byName.TryGetValue(normalizedName, out decimal byNamePrice))
            {
                return byNamePrice;
            }
        }

        return null;
    }

    private static List<Encoding> BuildCandidateEncodings(int preferredCodePage)
    {
        var list = new List<Encoding>(4);
        AddIfPossible(list, preferredCodePage);
        AddIfPossible(list, 866);
        AddIfPossible(list, 1251);
        AddIfPossible(list, 65001);
        return list;
    }

    private static void AddIfPossible(List<Encoding> sink, int codePage)
    {
        try
        {
            Encoding enc = Encoding.GetEncoding(codePage);
            if (!sink.Any(x => x.CodePage == enc.CodePage))
            {
                sink.Add(enc);
            }
        }
        catch
        {
            // ignore unavailable codepages
        }
    }

    /// <summary>Чтение файла снапшотом без блокировки записи (исходник может обновлять xStarter).</summary>
    private static byte[] ReadAllBytesShared(string path)
    {
        using FileStream fs = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var ms = new MemoryStream();
        fs.CopyTo(ms);
        return ms.ToArray();
    }

    private static Dictionary<string, decimal> BuildRecommendationByKey(IReadOnlyList<PricingRow> rows, Func<PricingRow, decimal?> getPrice)
    {
        var map = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        foreach (PricingRow row in rows)
        {
            decimal? price = getPrice(row);
            if (!price.HasValue || price.Value <= 0m)
            {
                continue;
            }

            map[row.ProductKey] = price.Value;
        }

        return map;
    }

    private static Dictionary<string, decimal> BuildRecommendationByCode(IReadOnlyList<PricingRow> rows, Func<PricingRow, decimal?> getPrice)
    {
        var map = new Dictionary<string, decimal>(StringComparer.Ordinal);
        foreach (PricingRow row in rows)
        {
            decimal? price = getPrice(row);
            if (!price.HasValue || price.Value <= 0m)
            {
                continue;
            }

            string code = NormalizeCodeForMatch(row.ProductCode);
            if (code.Length > 0)
            {
                if (!map.ContainsKey(code))
                {
                    map[code] = price.Value;
                }
            }
        }

        return map;
    }

    private static Dictionary<string, decimal> BuildRecommendationByName(IReadOnlyList<PricingRow> rows, Func<PricingRow, decimal?> getPrice)
    {
        var map = new Dictionary<string, decimal>(StringComparer.Ordinal);
        foreach (PricingRow row in rows)
        {
            decimal? price = getPrice(row);
            if (!price.HasValue || price.Value <= 0m)
            {
                continue;
            }

            string name = NormalizeNameForMatch(row.ProductName);
            if (name.Length > 0)
            {
                if (!map.ContainsKey(name))
                {
                    map[name] = price.Value;
                }
            }
        }

        return map;
    }

    private static string NormalizeNameForMatch(string? s)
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

    private static string NormalizeCodeForMatch(string? s)
    {
        string value = (s ?? string.Empty).Trim().ToUpperInvariant();
        if (value.Length == 0)
        {
            return string.Empty;
        }

        int ws = value.IndexOf(' ');
        if (ws > 0)
        {
            value = value[..ws];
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
}
