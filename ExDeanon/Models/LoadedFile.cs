namespace ExDeanon.Models;

public sealed class LoadedFile
{
    public required string FileName { get; init; }
    public required string FullPath { get; init; }
    public required string PriceListName { get; init; }
    public PriceSourceType SourceType { get; init; }

    /// <summary>Подпись FTP-профиля для колонок (когда источник — FTP).</summary>
    public string? FtpSourceLabel { get; init; }
}
