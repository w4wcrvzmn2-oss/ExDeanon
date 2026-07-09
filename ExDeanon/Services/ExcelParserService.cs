using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ExDeanon.Models;
using NDbfReader;

namespace ExDeanon.Services;

public sealed class ExcelParserService : IExcelParserService
{
    public Task<IReadOnlyList<PriceRecord>> ParseAsync(IReadOnlyList<LoadedFile> files, DbfParseOptions options)
    {
        List<PriceRecord> records = [];
        var snapshots = new List<string>();

        try
        {
        foreach (LoadedFile file in files)
        {
            if (!File.Exists(file.FullPath))
            {
                continue;
            }

            if (!file.FullPath.EndsWith(".dbf", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            // Читаем через снапшот с разделяемым доступом — файл может быть занят другим процессом.
            string snapshot = DbfFileAccess.CopyToTempShared(file.FullPath);
            snapshots.Add(snapshot);
            using Table table = Table.Open(snapshot);
            Reader reader = table.OpenReader(System.Text.Encoding.GetEncoding(866));

            if (!HasColumn(table, options.ProductNameColumn))
            {
                continue;
            }

            while (reader.Read())
            {
                string productName = Convert.ToString(reader.GetValue(options.ProductNameColumn))?.Trim() ?? string.Empty;
                if (string.IsNullOrWhiteSpace(productName))
                {
                    continue;
                }

                string? productCode = ReadOptionalString(table, reader, options.ProductCodeColumn);
                string? manufacturer = ReadOptionalString(table, reader, options.ManufacturerColumn);
                string? country = ReadOptionalString(table, reader, options.CountryColumn);
                decimal? topPrice = ReadOptionalDecimal(table, reader, options.TopPriceColumn);

                string productKey = ProductKeyHelper.FromCodeOrName(productCode, productName);
                string? ean13 = HasColumn(table, "EAN13")
                    ? ReadOptionalString(table, reader, "EAN13")
                    : null;

                decimal? supplierUnit = null;
                string? supplierCol = options.SupplierPriceColumn?.Trim();
                if (!string.IsNullOrEmpty(supplierCol) && HasColumn(table, supplierCol))
                {
                    object? supRaw = reader.GetValue(supplierCol);
                    if (TryParsePrice(supRaw, out decimal sup) && sup > 0m)
                    {
                        supplierUnit = sup;
                    }
                }

                foreach (string priceColumn in options.PriceColumns)
                {
                    if (!HasColumn(table, priceColumn))
                    {
                        continue;
                    }

                    object? rawValue = reader.GetValue(priceColumn);
                    if (!TryParsePrice(rawValue, out decimal price))
                    {
                        continue;
                    }

                    records.Add(new PriceRecord
                    {
                        ProductName = productName,
                        ProductKey = productKey,
                        ProductCode = productCode,
                        Manufacturer = manufacturer,
                        Country = country,
                        TopListPrice = topPrice,
                        Price = price,
                        PriceListName = $"{file.PriceListName}:{priceColumn}",
                        SourceType = file.SourceType,
                        SupplierUnitPrice = supplierUnit,
                        Ean13 = ean13
                    });
                }
            }
        }
        }
        finally
        {
            foreach (string t in snapshots)
            {
                DbfFileAccess.TryDeleteTemp(t);
            }
        }

        return Task.FromResult<IReadOnlyList<PriceRecord>>(records);
    }

    private static string? ReadOptionalString(Table table, Reader reader, string? columnName)
    {
        string? col = columnName?.Trim();
        if (string.IsNullOrEmpty(col) || !HasColumn(table, col))
        {
            return null;
        }

        string? s = Convert.ToString(reader.GetValue(col))?.Trim();
        return string.IsNullOrEmpty(s) ? null : s;
    }

    private static decimal? ReadOptionalDecimal(Table table, Reader reader, string? columnName)
    {
        string? col = columnName?.Trim();
        if (string.IsNullOrEmpty(col) || !HasColumn(table, col))
        {
            return null;
        }

        object? raw = reader.GetValue(col);
        return TryParsePrice(raw, out decimal d) ? d : null;
    }

    private static bool HasColumn(Table table, string columnName)
    {
        return table.Columns.Any(c => c.Name.Equals(columnName, StringComparison.OrdinalIgnoreCase));
    }

    private static bool TryParsePrice(object? rawValue, out decimal price)
    {
        if (rawValue is null)
        {
            price = 0;
            return false;
        }

        if (rawValue is decimal d)
        {
            price = d;
            return true;
        }

        if (rawValue is double db)
        {
            price = (decimal)db;
            return true;
        }

        if (rawValue is float f)
        {
            price = (decimal)f;
            return true;
        }

        string text = Convert.ToString(rawValue)?.Trim() ?? string.Empty;
        text = text
            .Replace("р.", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("р", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace(" ", string.Empty);

        return decimal.TryParse(text, NumberStyles.Any, CultureInfo.GetCultureInfo("ru-RU"), out price) ||
               decimal.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out price);
    }
}
