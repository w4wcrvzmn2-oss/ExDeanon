namespace ExDeanon.Models;

public sealed class PriceRecord
{
    public required string ProductName { get; init; }
    public required string ProductKey { get; init; }
    public string? ProductCode { get; init; }
    public string? Manufacturer { get; init; }
    public string? Country { get; init; }
    public decimal? TopListPrice { get; init; }

    public decimal Price { get; init; }
    public required string PriceListName { get; init; }
    public PriceSourceType SourceType { get; init; }

    /// <summary>Закупочная цена из DBF (одна на строку товара), если задана колонка в справке.</summary>
    public decimal? SupplierUnitPrice { get; init; }

    /// <summary>Штрихкод EAN13 — используется как первичный ключ сопоставления между прайсами.</summary>
    public string? Ean13 { get; init; }
}
