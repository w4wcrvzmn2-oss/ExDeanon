using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ExDeanon.Models;

public partial class DbfColumnSettings : ObservableObject
{
    [ObservableProperty]
    private string _productNameColumn = "NAME";

    [ObservableProperty]
    private string _productCodeColumn = "";

    [ObservableProperty]
    private string _topPriceColumn = "";

    [ObservableProperty]
    private string _manufacturerColumn = "";

    [ObservableProperty]
    private string _countryColumn = "";

    [ObservableProperty]
    private string _priceColumnsInput = "PRICE";

    [ObservableProperty]
    private string _supplierPriceColumn = "";

    /// <summary>Режим «общая наценка»: показать рекомендацию одной наценки на все позиции с конкурентами.</summary>
    [ObservableProperty]
    private bool _useGlobalMarkup;

    /// <summary>Сохранённые FTP-источники прайсов (DBF).</summary>
    public ObservableCollection<FtpPricelistSource> FtpPricelistSources { get; } = [];

    /// <summary>Задачи автоматизации (фоновый запуск по таймеру).</summary>
    public ObservableCollection<AutomationTask> AutomationTasks { get; } = [];

    /// <summary>
    /// Сводный список препаратов по всем FTP (без дублей по наименованию; код и цена не задают дубль).
    /// </summary>
    public ObservableCollection<MergedPrepItem> FtpUnifiedPrepList { get; } = [];

    /// <summary>
    /// После «Обновить список с FTP»: цена «Топ» из прайса FTP, помеченного как наш прайс (ключ — наименование).
    /// </summary>
    public Dictionary<string, decimal?> OwnFtpTopPriceByProductName { get; } =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Сохранённые ширины колонок главной таблицы (ключ — свойство строки).</summary>
    public Dictionary<string, double> SavedProductGridColumnWidths { get; } =
        new(StringComparer.OrdinalIgnoreCase);

    [ObservableProperty]
    private string _mainSheetValidationHint = "";

    [ObservableProperty]
    private HintAccent _mainSheetValidationAccent;

    [ObservableProperty]
    private string _mainSheetCardAccentHex = "#BDBDBD";
}

public partial class DbfColumnSettings
{
    public bool MainSheetHintVisible => !string.IsNullOrWhiteSpace(MainSheetValidationHint);

    partial void OnMainSheetValidationHintChanged(string value)
    {
        OnPropertyChanged(nameof(MainSheetHintVisible));
    }
}
