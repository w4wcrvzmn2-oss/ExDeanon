using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ExDeanon.Models;
using ExDeanon.Services;
using ExDeanon.Services.Automation;
using ExDeanon.Services.Ftp;
using ExDeanon.Services.Settings;
using ExDeanon.Views;

namespace ExDeanon.ViewModels;

public partial class MainWindowViewModel : ViewModelBase
{
    private readonly record struct FagotTemplateSource(
        string DbfPath,
        IReadOnlyList<string> PriceColumns,
        string ProductNameColumn,
        string? ProductCodeColumn,
        int DbfCodePage);

    private readonly IFileLoaderService _fileLoaderService;
    private readonly IExcelParserService _excelParserService;
    private readonly IPricingService _pricingService;
    private readonly IExcelExportService _excelExportService;
    private readonly IAppSettingsStore _appSettingsStore;
    private readonly IFtpCatalogMergeService _ftpCatalogMerge;
    private readonly IAutomationService _automation;
    private PricingReport? _lastReport;

    private readonly List<LoadedFile> _loadedFiles = [];

    [ObservableProperty]
    private string _statusMessage = "Готово.";

    public DbfColumnSettings ColumnSettings { get; }

    public ObservableCollection<ProductGridRow> ProductRows { get; } = [];
    public ObservableCollection<ProductGridRow> FilteredProductRows { get; } = [];
    public ObservableCollection<string> Logs { get; } = [];

    [ObservableProperty]
    private string _searchText = string.Empty;

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    private void ApplyFilter()
    {
        string q = (SearchText ?? string.Empty).Trim();
        FilteredProductRows.Clear();
        foreach (ProductGridRow r in ProductRows)
        {
            if (q.Length == 0 ||
                r.ProductName?.Contains(q, StringComparison.OrdinalIgnoreCase) == true)
            {
                FilteredProductRows.Add(r);
            }
        }
    }

    /// <summary>Подписи FTP-колонок (порядок как в Справке), для построения DataGrid.</summary>
    public IReadOnlyList<string> FtpColumnHeaders { get; private set; } = [];

    public event EventHandler? ProductGridLayoutChanged;

    public MainWindowViewModel(
        IFileLoaderService fileLoaderService,
        IExcelParserService excelParserService,
        IPricingService pricingService,
        IExcelExportService excelExportService,
        DbfColumnSettings columnSettings,
        IAppSettingsStore appSettingsStore,
        IFtpCatalogMergeService ftpCatalogMerge,
        IAutomationService automation)
    {
        _fileLoaderService = fileLoaderService;
        _excelParserService = excelParserService;
        _pricingService = pricingService;
        _excelExportService = excelExportService;
        _appSettingsStore = appSettingsStore;
        _ftpCatalogMerge = ftpCatalogMerge;
        _automation = automation;
        ColumnSettings = columnSettings;

        _automation.Log += OnAutomationLog;
    }

    private void OnAutomationLog(string message) => AddLog(message);

    /// <summary>
    /// Неблокирующее сохранение при закрытии окна, чтобы UI не "залипал" на крестике.
    /// </summary>
    public void PersistSettingsToDisk()
    {
        _ = Task.Run(async () =>
        {
            try
            {
                await _appSettingsStore.SaveAsync(ColumnSettings).ConfigureAwait(false);
            }
            catch
            {
                // сохранение настроек лучше не ломает закрытие окна
            }
        });
    }

    [RelayCommand]
    private void ClearLogs()
    {
        Logs.Clear();
    }

    [RelayCommand]
    private async Task ExportLogsAsync(Window? owner)
    {
        if (owner is null || Logs.Count == 0)
        {
            return;
        }

        string suggested = $"exdeanon-log-{DateTime.Now:yyyyMMdd-HHmmss}.txt";

        IStorageFile? file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Экспорт журнала",
            DefaultExtension = "txt",
            SuggestedFileName = suggested,
            FileTypeChoices =
            [
                new FilePickerFileType("Текстовый файл")
                {
                    Patterns = ["*.txt"],
                    MimeTypes = ["text/plain"],
                },
            ],
        });

        if (file is null)
        {
            return;
        }

        await using Stream stream = await file.OpenWriteAsync();
        await using var writer = new StreamWriter(stream, leaveOpen: false);
        foreach (string line in Logs)
        {
            await writer.WriteLineAsync(line).ConfigureAwait(false);
        }
    }

    [RelayCommand]
    private void OpenHelp(Window? owner)
    {
        if (owner is null)
        {
            AddLog("Не удалось открыть справку.");
            return;
        }

        var helpWindow = new HelpWindow
        {
            DataContext = new HelpWindowViewModel(ColumnSettings, _appSettingsStore, _ftpCatalogMerge, _automation)
        };
        // При закрытии Справки пересобираем таблицу: убранные галочкой «вкл» прайсы
        // (и их колонки) исчезают сразу, без повторного Process.
        helpWindow.Closed += (_, _) => RefreshGridFromLastReport();
        helpWindow.Show(owner);
    }

    /// <summary>Пересобирает таблицу из последнего отчёта под текущий набор включённых прайсов.</summary>
    public void RefreshGridFromLastReport()
    {
        FtpColumnHeaders = ProductGridBuilder.BuildFtpHeaderNames(ColumnSettings);

        if (_lastReport is not null)
        {
            IReadOnlyList<ProductGridRow> gridRows = ProductGridBuilder.BuildRows(
                _lastReport, FtpColumnHeaders, ColumnSettings.UseGlobalMarkup, ColumnSettings);
            ProductRows.Clear();
            foreach (ProductGridRow r in gridRows)
            {
                ProductRows.Add(r);
            }

            ApplyFilter();
        }

        ProductGridLayoutChanged?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private async Task LoadFilesAsync(Window? owner)
    {
        if (owner is null)
        {
            AddLog("Окно недоступно.");
            return;
        }

        IReadOnlyList<LoadedFile> files = await _fileLoaderService.PickFilesAsync(owner);

        _loadedFiles.Clear();
        _loadedFiles.AddRange(files);
        ProductRows.Clear();
        FilteredProductRows.Clear();
        FtpColumnHeaders = ProductGridBuilder.BuildFtpHeaderNames(ColumnSettings);
        ProductGridLayoutChanged?.Invoke(this, EventArgs.Empty);

        StatusMessage = $"Загружено файлов: {_loadedFiles.Count}. Нажмите Process для таблицы.";
        AddLog(StatusMessage);
    }

    [RelayCommand]
    private async Task ProcessAsync(Window? owner)
    {
        if (owner is null)
        {
            AddLog("Окно недоступно.");
            return;
        }

        PricingCatalogValidation.RefreshConfigurationHints(ColumnSettings);
        if (ColumnSettings.MainSheetHintVisible)
        {
            AddLog($"Справка (колонки DBF): {ColumnSettings.MainSheetValidationHint}");
        }

        foreach (FtpPricelistSource src in ColumnSettings.FtpPricelistSources)
        {
            if (src.ConfigHintVisible)
            {
                AddLog($"Справка ({PricingCatalogValidation.FtpSourceDisplayName(src)}): {src.ConfigValidationHint}");
            }
        }

        StatusMessage = "Загрузка прайсов из источников…";
        AddLog(StatusMessage);
        IReadOnlyList<PriceRecord> ftpPriceRecords = await _ftpCatalogMerge.MergeAsync(
            ColumnSettings,
            new Progress<string>(AddLog),
            CancellationToken.None);

        if (_loadedFiles.Count == 0 && ftpPriceRecords.Count == 0)
        {
            AddLog(
                "Нет данных: загрузите DBF (Load DBF Files) или настройте FTP в Справке (хост, файл, колонки) и проверьте, что с сервера приходят строки с ценами.");
            StatusMessage = "Нет данных для расчёта.";
            return;
        }

        IReadOnlyList<PriceRecord> normalizedRecords;
        if (_loadedFiles.Count == 0)
        {
            normalizedRecords = Array.Empty<PriceRecord>();
            AddLog("Локальные DBF не выбраны — расчёт только по прайсам с FTP.");
        }
        else
        {
            StatusMessage = "Разбор файлов…";
            AddLog(StatusMessage);

            DbfParseOptions? parseOptions = BuildParseOptions();
            if (parseOptions is null)
            {
                return;
            }

            normalizedRecords = await _excelParserService.ParseAsync(_loadedFiles, parseOptions);
            AddLog($"Разобрано записей (локальные DBF): {normalizedRecords.Count}.");
        }

        List<PriceRecord> allRecords = new List<PriceRecord>(normalizedRecords.Count + ftpPriceRecords.Count);
        allRecords.AddRange(normalizedRecords);
        allRecords.AddRange(ftpPriceRecords);
        AddLog($"Всего записей для ценообразования: {allRecords.Count} (в т.ч. с FTP: {ftpPriceRecords.Count}).");

        StatusMessage = "Ценообразование…";
        AddLog(StatusMessage);

        PricingReport report = _pricingService.BuildUpdatedPrices(
            allRecords,
            ColumnSettings.UseGlobalMarkup);
        _lastReport = report;

        if (ColumnSettings.UseGlobalMarkup)
        {
            if (report.GlobalSuggestedMarkupPercent.HasValue)
            {
                AddLog(
                    $"Общая наценка (по позициям с внешними ценами): {report.GlobalSuggestedMarkupPercent.Value:0.##}% от закупа.");
            }
            else
            {
                AddLog("Общая наценка: нет данных — колонка закупа и внешние цены (конкуренты/FTP).");
            }
        }

        foreach (string warning in report.PriceWarnings)
        {
            AddLog(warning);
        }

        FtpColumnHeaders = ProductGridBuilder.BuildFtpHeaderNames(ColumnSettings);
        IReadOnlyList<ProductGridRow> gridRows = ProductGridBuilder.BuildRows(
            report,
            FtpColumnHeaders,
            ColumnSettings.UseGlobalMarkup,
            ColumnSettings);

        ProductRows.Clear();
        foreach (ProductGridRow r in gridRows)
        {
            ProductRows.Add(r);
        }

        ApplyFilter();
        ProductGridLayoutChanged?.Invoke(this, EventArgs.Empty);

        StatusMessage = "Сохранение отчёта…";
        AddLog(StatusMessage);
        string? outputPath = await _excelExportService.SaveReportAsync(owner, report);
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            StatusMessage = "Сохранение отменено.";
            AddLog(StatusMessage);
            return;
        }

        StatusMessage = $"Готово. Отчёт: {outputPath}";
        AddLog(StatusMessage);
    }

    [RelayCommand]
    private async Task ApproveAsync(Window? owner)
    {
        if (owner is null)
        {
            AddLog("Окно недоступно.");
            return;
        }

        if (_lastReport is null || _lastReport.Rows.Count == 0)
        {
            AddLog("Нет результатов Process для одобрения. Сначала выполните анализ.");
            return;
        }

        FagotTemplateSource? template = ResolveFagotTemplateSource();
        if (!template.HasValue)
        {
            AddLog("Не найден исходный DBF Фагот. Загрузите локальный Фагот-файл (Load DBF Files) или укажите локальный источник с флагом «Прайс Фагот».");
            return;
        }

        if (template.Value.PriceColumns.Count == 0)
        {
            AddLog("Не удалось определить колонку цены Фагот (в Справке заполните «Цена Топ» или первую колонку в «Цены»).");
            return;
        }

        AddLog($"Одобрить: файл = {template.Value.DbfPath}");
        AddLog($"Одобрить: колонка наименования = {template.Value.ProductNameColumn}");
        AddLog($"Одобрить: колонки цены для обновления DBF = {string.Join(", ", template.Value.PriceColumns)}");

        PricingReport capturedReport = _lastReport;
        // priceSelector возвращает ту же цену, что показана в колонке «Rec цена» грида
        // (учитывает режим «Общая наценка»).
        Func<PricingRow, decimal?> priceSelector =
            row => ProductGridBuilder.GetRecommendedPrice(row, capturedReport);

        List<PricingRow> rowsWithRecommendations = _lastReport.Rows
            .Where(x => priceSelector(x) is decimal p && p > 0m)
            .ToList();
        if (rowsWithRecommendations.Count == 0)
        {
            AddLog("Нет строк с рекомендуемой ценой для добавки Фагот.");
            return;
        }

        AddLog($"Одобрить: строк с ценой для записи = {rowsWithRecommendations.Count}");

        StatusMessage = "Подготовка добавки Фагот (DBF)…";
        AddLog(StatusMessage);
        FagotUpdateResult result = await _excelExportService.ApplyFagotSupplementInPlaceAsync(
            template.Value.DbfPath,
            template.Value.PriceColumns,
            template.Value.ProductNameColumn,
            template.Value.ProductCodeColumn,
            template.Value.DbfCodePage,
            rowsWithRecommendations,
            priceSelector);
        if (!result.Success)
        {
            StatusMessage = "Одобрение не выполнено.";
            AddLog($"{StatusMessage} {result.ErrorMessage}");
            return;
        }

        StatusMessage = $"Файл Фагот обновлён на месте: {template.Value.DbfPath}";
        AddLog(StatusMessage);
        AddLog($"Обновлено строк по цене: {result.UpdatedRows} из {result.TotalRows}.");
        if (result.UpdatedRows == 0 && result.TotalRows > 0)
        {
            AddLog("Совет: ни одна строка DBF не совпала с отчётом. Проверьте в Справке→FTP: колонку наименования (например PRODUCT или NAME) и кодировку файла.");
        }
        if (!string.IsNullOrWhiteSpace(result.BackupPath))
        {
            AddLog($"Backup сохранён: {result.BackupPath}");
        }
    }

    private IReadOnlyList<string> ResolveMainPriceColumns()
    {
        var cols = new List<string>();

        // Явно указанная колонка цены (часто это COST) должна быть приоритетно включена.
        if (!string.IsNullOrWhiteSpace(ColumnSettings.TopPriceColumn))
        {
            cols.Add(ColumnSettings.TopPriceColumn.Trim());
        }

        cols.AddRange(ColumnSettings.PriceColumnsInput
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim())
            .ToList());

        return cols
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private FagotTemplateSource? ResolveFagotTemplateSource()
    {
        // Приоритет: источник из вкладки FTP с явно настроенными колонками.
        // Загруженный через Load DBF Files файл использует глобальные настройки вкладки «Колонки DBF»,
        // что неверно когда пользователь настроил колонки только в карточке FTP.
        FtpPricelistSource? localFlagged = ColumnSettings.FtpPricelistSources.FirstOrDefault(x =>
            x.IsFagotTopPriceSource &&
            x.IsLocalFileSource &&
            !string.IsNullOrWhiteSpace(x.LocalDbfPath) &&
            File.Exists(x.LocalDbfPath));
        if (localFlagged is not null)
        {
            string? codeCol = string.IsNullOrWhiteSpace(localFlagged.FtpProductCodeColumn)
                ? null
                : localFlagged.FtpProductCodeColumn.Trim();

            IReadOnlyList<string> ftpCols = ResolveFtpSourcePriceColumns(localFlagged);
            IReadOnlyList<string> mainCols = ResolveMainPriceColumns();
            IReadOnlyList<string> mergedCols = ftpCols
                .Concat(mainCols)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            return new FagotTemplateSource(
                localFlagged.LocalDbfPath.Trim(),
                mergedCols,
                localFlagged.FtpProductNameColumn.Trim(),
                codeCol,
                FtpEncodingHelper.GetEncoding(localFlagged.EncodingOption).CodePage);
        }

        LoadedFile? localFagot = _loadedFiles.FirstOrDefault(x =>
            x.SourceType == PriceSourceType.Fagot &&
            !string.IsNullOrWhiteSpace(x.FullPath) &&
            File.Exists(x.FullPath));
        if (localFagot is not null)
        {
            string? codeCol = string.IsNullOrWhiteSpace(ColumnSettings.ProductCodeColumn)
                ? null
                : ColumnSettings.ProductCodeColumn.Trim();
            return new FagotTemplateSource(
                localFagot.FullPath,
                ResolveMainPriceColumns(),
                ColumnSettings.ProductNameColumn.Trim(),
                codeCol,
                866);
        }

        return null;
    }

    private static IReadOnlyList<string> ResolveFtpSourcePriceColumns(FtpPricelistSource source)
    {
        var cols = new List<string>();
        if (!string.IsNullOrWhiteSpace(source.FtpTopPriceColumn))
        {
            cols.Add(source.FtpTopPriceColumn.Trim());
        }

        if (!string.IsNullOrWhiteSpace(source.FtpTradePriceColumn))
        {
            cols.Add(source.FtpTradePriceColumn.Trim());
        }

        cols.AddRange(source.FtpPriceColumnsInput
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim()));

        return cols.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private DbfParseOptions? BuildParseOptions()
    {
        if (string.IsNullOrWhiteSpace(ColumnSettings.ProductNameColumn))
        {
            AddLog("Укажите колонку наименования в Справке.");
            return null;
        }

        List<string> priceColumns = ColumnSettings.PriceColumnsInput
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .ToList();

        if (priceColumns.Count == 0)
        {
            AddLog("Укажите хотя бы одну колонку цены в Справке.");
            return null;
        }

        string? supplierCol = string.IsNullOrWhiteSpace(ColumnSettings.SupplierPriceColumn)
            ? null
            : ColumnSettings.SupplierPriceColumn.Trim();

        static string? TrimOrNull(string? s) =>
            string.IsNullOrWhiteSpace(s) ? null : s.Trim();

        return new DbfParseOptions
        {
            ProductNameColumn = ColumnSettings.ProductNameColumn.Trim(),
            PriceColumns = priceColumns,
            ProductCodeColumn = TrimOrNull(ColumnSettings.ProductCodeColumn),
            TopPriceColumn = TrimOrNull(ColumnSettings.TopPriceColumn),
            ManufacturerColumn = TrimOrNull(ColumnSettings.ManufacturerColumn),
            CountryColumn = TrimOrNull(ColumnSettings.CountryColumn),
            SupplierPriceColumn = supplierCol
        };
    }

    private void AddLog(string message)
    {
        Logs.Add($"{DateTime.Now:HH:mm:ss}  {message}");
    }
}
