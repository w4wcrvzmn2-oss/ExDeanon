using System;
using System.Collections.Generic;
using System.Linq;
using NDbfReader;

namespace ExDeanon.Services;

/// <summary>
/// Чтение списка полей DBF и автоподстановка колонок по словарю синонимов —
/// чтобы не вбивать имена колонок руками при добавлении прайса.
/// </summary>
public static class DbfSchemaHelper
{
    // Имена полей в заголовке DBF — ASCII, поэтому кодировка для их чтения не нужна.
    public static IReadOnlyList<string> ReadColumns(string dbfPath)
    {
        // Снапшот с разделяемым доступом — файл может быть занят другим процессом.
        string snapshot = DbfFileAccess.CopyToTempShared(dbfPath);
        try
        {
            using Table table = Table.Open(snapshot);
            return table.Columns.Select(c => c.Name).ToList();
        }
        finally
        {
            DbfFileAccess.TryDeleteTemp(snapshot);
        }
    }

    public sealed record ColumnGuess(
        string? Name,
        string? Code,
        string? Manufacturer,
        string? Country,
        string? Price);

    private static readonly string[] NameAliases = ["NAME", "PRODUCT", "NAIM", "NAIMEN", "TOVAR", "GOODS", "GOODSNAME"];
    private static readonly string[] CodeAliases = ["CODE", "CODEPST", "GOODSCODE", "ARTICUL", "ART", "KOD"];
    private static readonly string[] ManufacturerAliases = ["FIRM", "PRODUCER", "PROIZV", "MANUF", "MAKER", "BRAND"];
    private static readonly string[] CountryAliases = ["COUNTRY", "STRANA", "COUNTRYNAME"];
    private static readonly string[] PriceAliases = ["PRICE1", "PRICE", "COST", "CENA", "OPT", "PRICE2", "ZAKUP"];

    public static ColumnGuess GuessColumns(IReadOnlyList<string> columns)
    {
        return new ColumnGuess(
            Pick(columns, NameAliases),
            Pick(columns, CodeAliases),
            Pick(columns, ManufacturerAliases),
            Pick(columns, CountryAliases),
            Pick(columns, PriceAliases));
    }

    private static string? Pick(IReadOnlyList<string> columns, string[] aliases)
    {
        // Сначала точное совпадение (приоритет порядка в aliases), затем «содержит».
        foreach (string alias in aliases)
        {
            string? exact = columns.FirstOrDefault(c => c.Equals(alias, StringComparison.OrdinalIgnoreCase));
            if (exact is not null)
            {
                return exact;
            }
        }

        foreach (string alias in aliases)
        {
            string? part = columns.FirstOrDefault(c => c.Contains(alias, StringComparison.OrdinalIgnoreCase));
            if (part is not null)
            {
                return part;
            }
        }

        return null;
    }
}
