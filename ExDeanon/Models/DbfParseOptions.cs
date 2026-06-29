using System.Collections.Generic;

namespace ExDeanon.Models;

public sealed class DbfParseOptions
{
    public required string ProductNameColumn { get; init; }
    public required IReadOnlyList<string> PriceColumns { get; init; }

    public string? ProductCodeColumn { get; init; }
    public string? TopPriceColumn { get; init; }
    public string? ManufacturerColumn { get; init; }
    public string? CountryColumn { get; init; }

    /// <summary>Необязательное поле закупочной цены в DBF (например OPT).</summary>
    public string? SupplierPriceColumn { get; init; }
}
