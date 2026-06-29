using System;
using System.Collections.Generic;

namespace ExDeanon.Services.Settings;

internal sealed class AppSettingsDto
{
    public string ProductNameColumn { get; set; } = "NAME";
    public string ProductCodeColumn { get; set; } = "";
    public string TopPriceColumn { get; set; } = "";
    public string ManufacturerColumn { get; set; } = "";
    public string CountryColumn { get; set; } = "";
    public string PriceColumnsInput { get; set; } = "PRICE";
    public string SupplierPriceColumn { get; set; } = "";
    public bool UseGlobalMarkup { get; set; }

    /// <summary>Ширины колонок главной таблицы (ключ = имя свойства строки).</summary>
    public Dictionary<string, double>? ProductGridColumnWidths { get; set; }

    public List<FtpSourceDto> FtpPricelistSources { get; set; } = [];

    public List<AutomationTaskDto> AutomationTasks { get; set; } = [];
}

internal sealed class AutomationTaskDto
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public bool IsEnabled { get; set; } = true;
    public int IntervalMinutes { get; set; } = 15;
    public string OutputFolder { get; set; } = "";
    public DateTime? LastRunUtc { get; set; }
    public List<AutomationTaskSourceDto> Sources { get; set; } = [];
}

internal sealed class AutomationTaskSourceDto
{
    public Guid SourceId { get; set; }
    public string SourceLabel { get; set; } = "";
    public bool Included { get; set; } = true;
    public bool IsOurs { get; set; }
    public string AdjustmentInput { get; set; } = "";
}

internal sealed class FtpSourceDto
{
    public Guid Id { get; set; }
    public string DisplayName { get; set; } = "";
    public int SourceModeIndex { get; set; }
    public string LocalDbfPath { get; set; } = "";
    public string Host { get; set; } = "";
    public decimal Port { get; set; } = 21;
    public string UserName { get; set; } = "";
    public string Password { get; set; } = "";
    public string RemoteDirectory { get; set; } = "/";
    public string RemoteFileName { get; set; } = "price.dbf";
    public bool UsePassive { get; set; } = true;
    public bool UseFtps { get; set; }
    public bool IsFagotTopPriceSource { get; set; }

    /// <summary>Загружать источник при Process. Старые конфиги без поля считаем включёнными.</summary>
    public bool IsEnabledForLoad { get; set; } = true;
    public int DbfEncodingIndex { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public string FtpProductNameColumn { get; set; } = "NAME";
    public string FtpProductCodeColumn { get; set; } = "";
    public string FtpManufacturerColumn { get; set; } = "";
    public string FtpCountryColumn { get; set; } = "";
    public string FtpTopPriceColumn { get; set; } = "";
    public string FtpTradePriceColumn { get; set; } = "";
    public string FtpPriceColumnsInput { get; set; } = "";
    public string FtpSupplierPriceColumn { get; set; } = "";
    public string SourcePriceAdjustmentInput { get; set; } = "";
    public decimal SourcePriceAdjustmentPercent { get; set; }
}
