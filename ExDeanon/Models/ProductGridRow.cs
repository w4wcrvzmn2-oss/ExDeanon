namespace ExDeanon.Models;

/// <summary>Строка основной таблицы на главном окне.</summary>
public sealed class ProductGridRow
{
    public string ProductCode { get; set; } = "";
    public decimal? TopPrice { get; set; }
    public string ProductName { get; set; } = "";
    public string Manufacturer { get; set; } = "";
    public string Country { get; set; } = "";

    /// <summary>Рек. цена: с учётом переключателя «Общая наценка».</summary>
    public decimal? RecommendedPrice { get; set; }

    public decimal? FagotPrice { get; set; }
    public string FagotRub { get; set; } = "0.00";

    public decimal? Ftp0Price { get; set; }
    public string? Ftp0Rub { get; set; }
    public decimal? Ftp1Price { get; set; }
    public string? Ftp1Rub { get; set; }
    public decimal? Ftp2Price { get; set; }
    public string? Ftp2Rub { get; set; }
    public decimal? Ftp3Price { get; set; }
    public string? Ftp3Rub { get; set; }
    public decimal? Ftp4Price { get; set; }
    public string? Ftp4Rub { get; set; }
    public decimal? Ftp5Price { get; set; }
    public string? Ftp5Rub { get; set; }
    public decimal? Ftp6Price { get; set; }
    public string? Ftp6Rub { get; set; }
    public decimal? Ftp7Price { get; set; }
    public string? Ftp7Rub { get; set; }
}
