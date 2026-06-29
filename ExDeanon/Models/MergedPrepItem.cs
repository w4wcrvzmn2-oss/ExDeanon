namespace ExDeanon.Models;

/// <summary>
/// Строка сводного списка препаратов по всем FTP: дубликаты по наименованию схлопываются
/// (код и цена не участвуют в определении дубля).
/// </summary>
public sealed class MergedPrepItem
{
    public string Name { get; set; } = "";
    public string Code { get; set; } = "";
    public string Manufacturer { get; set; } = "";
    public string Country { get; set; } = "";
    public string TopPrice { get; set; } = "";

    /// <summary>Цена из колонки прайса поставщика (настраивается для каждого FTP).</summary>
    public string TradePrice { get; set; } = "";
}
