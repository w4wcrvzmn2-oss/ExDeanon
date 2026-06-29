using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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

namespace ExDeanon.ViewModels;

public partial class HelpWindowViewModel : ViewModelBase
{
    private readonly IAppSettingsStore _appSettingsStore;
    private readonly IFtpCatalogMergeService _ftpCatalogMerge;
    private readonly IAutomationService _automation;

    public HelpWindowViewModel(
        DbfColumnSettings settings,
        IAppSettingsStore appSettingsStore,
        IFtpCatalogMergeService ftpCatalogMerge,
        IAutomationService automation)
    {
        Settings = settings;
        _appSettingsStore = appSettingsStore;
        _ftpCatalogMerge = ftpCatalogMerge;
        _automation = automation;
        ReapplyValidationHints();
        SyncAllTaskSources();
    }

    /// <summary>Синхронизирует прайсы каждой задачи с текущим списком подключённых источников.</summary>
    private void SyncAllTaskSources()
    {
        foreach (AutomationTask task in Settings.AutomationTasks)
        {
            SyncTaskSources(task);
        }
    }

    private void SyncTaskSources(AutomationTask task)
    {
        List<FtpPricelistSource> connected = Settings.FtpPricelistSources.ToList();
        HashSet<Guid> validIds = connected.Select(s => s.Id).ToHashSet();

        for (int i = task.Sources.Count - 1; i >= 0; i--)
        {
            if (!validIds.Contains(task.Sources[i].SourceId))
            {
                task.Sources.RemoveAt(i);
            }
        }

        foreach (FtpPricelistSource s in connected)
        {
            AutomationTaskSource? existing = task.Sources.FirstOrDefault(x => x.SourceId == s.Id);
            if (existing is null)
            {
                task.Sources.Add(new AutomationTaskSource
                {
                    SourceId = s.Id,
                    SourceLabel = s.LoadListLabel,
                    Included = true,
                    IsOurs = s.IsFagotTopPriceSource
                });
            }
            else
            {
                existing.SourceLabel = s.LoadListLabel;
            }
        }
    }

    [RelayCommand]
    private void AddTask()
    {
        var task = new AutomationTask();
        SyncTaskSources(task);
        Settings.AutomationTasks.Add(task);
    }

    [RelayCommand]
    private void RemoveTask(AutomationTask? task)
    {
        if (task is null)
        {
            return;
        }

        Settings.AutomationTasks.Remove(task);
    }

    [RelayCommand]
    private async Task RunTaskNowAsync(AutomationTask? task)
    {
        if (task is null)
        {
            return;
        }

        SyncTaskSources(task);
        await _automation.RunTaskNowAsync(task);
    }

    private void ReapplyValidationHints() =>
        PricingCatalogValidation.RefreshConfigurationHints(Settings);

    public DbfColumnSettings Settings { get; }

    [ObservableProperty]
    private string _ftpPanelStatus = "";

    [RelayCommand]
    private async Task SaveSettingsAsync()
    {
        try
        {
            await _appSettingsStore.SaveAsync(Settings);
            FtpPanelStatus = "Сохранено в программе.";
            ReapplyValidationHints();
        }
        catch (Exception ex)
        {
            FtpPanelStatus = $"Ошибка сохранения: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task RefreshFtpCatalogAsync()
    {
        FtpPanelStatus = "Загрузка с FTP…";
        try
        {
            await _ftpCatalogMerge.MergeAsync(
                Settings,
                new Progress<string>(m => FtpPanelStatus = m),
                CancellationToken.None);
            FtpPanelStatus = $"Готово. Уникальных наименований: {Settings.FtpUnifiedPrepList.Count}";
        }
        catch (Exception ex)
        {
            FtpPanelStatus = $"Ошибка: {ex.Message}";
        }
        finally
        {
            ReapplyValidationHints();
        }
    }

    [RelayCommand]
    private void AddFtp()
    {
        var src = new FtpPricelistSource
        {
            CreatedAtUtc = DateTime.UtcNow
        };
        Settings.FtpPricelistSources.Add(src);
        ReapplyValidationHints();
        SyncAllTaskSources();
    }

    [RelayCommand]
    private void RemoveFtp(FtpPricelistSource? item)
    {
        if (item is null)
        {
            return;
        }

        Settings.FtpPricelistSources.Remove(item);
        ReapplyValidationHints();
        SyncAllTaskSources();
    }

    [RelayCommand]
    private void DuplicateFtp(FtpPricelistSource? item)
    {
        if (item is null)
        {
            return;
        }

        FtpPricelistSource copy = item.DuplicateNew();
        copy.DisplayName = string.IsNullOrWhiteSpace(item.DisplayName)
            ? "Копия"
            : item.DisplayName.Trim() + " (копия)";

        int idx = Settings.FtpPricelistSources.IndexOf(item);
        if (idx < 0)
        {
            Settings.FtpPricelistSources.Add(copy);
        }
        else
        {
            Settings.FtpPricelistSources.Insert(idx + 1, copy);
        }

        ReapplyValidationHints();
        SyncAllTaskSources();
        FtpPanelStatus = $"Дублирован источник: {copy.LoadListLabel}";
    }

    [RelayCommand]
    private void AutoDetectColumns(FtpPricelistSource? item)
    {
        if (item is null)
        {
            return;
        }

        if (!item.IsLocalFileSource || string.IsNullOrWhiteSpace(item.LocalDbfPath))
        {
            FtpPanelStatus = "Авто-колонки доступны для локального файла с указанным путём (для FTP — после загрузки).";
            return;
        }

        string path = item.LocalDbfPath.Trim();
        if (!File.Exists(path))
        {
            FtpPanelStatus = $"Файл не найден: {path}";
            return;
        }

        try
        {
            IReadOnlyList<string> cols = DbfSchemaHelper.ReadColumns(path);
            if (cols.Count == 0)
            {
                FtpPanelStatus = "В файле не найдено колонок.";
                return;
            }

            DbfSchemaHelper.ColumnGuess g = DbfSchemaHelper.GuessColumns(cols);
            var filled = new List<string>();
            if (g.Name is not null) { item.FtpProductNameColumn = g.Name; filled.Add($"наим.={g.Name}"); }
            if (g.Code is not null) { item.FtpProductCodeColumn = g.Code; filled.Add($"код={g.Code}"); }
            if (g.Manufacturer is not null) { item.FtpManufacturerColumn = g.Manufacturer; filled.Add($"произв.={g.Manufacturer}"); }
            if (g.Country is not null) { item.FtpCountryColumn = g.Country; filled.Add($"страна={g.Country}"); }
            if (g.Price is not null) { item.FtpTradePriceColumn = g.Price; filled.Add($"цена={g.Price}"); }

            ReapplyValidationHints();
            string mapped = filled.Count > 0 ? string.Join(", ", filled) : "ничего не распознал — заполните вручную";
            FtpPanelStatus = $"Колонки файла: {string.Join(", ", cols)}. Подставлено: {mapped}.";
        }
        catch (Exception ex)
        {
            FtpPanelStatus = $"Не удалось прочитать колонки: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task ExportSourcesAsync(Window? owner)
    {
        if (owner is null)
        {
            return;
        }

        if (Settings.FtpPricelistSources.Count == 0)
        {
            FtpPanelStatus = "Нет источников для экспорта.";
            return;
        }

        IStorageFile? file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Экспорт источников FTP",
            SuggestedFileName = $"ftp_sources_{DateTime.Now:yyyyMMdd_HHmm}.json",
            DefaultExtension = "json",
            FileTypeChoices =
            [
                new FilePickerFileType("JSON") { Patterns = ["*.json"] },
            ],
        });

        if (file is null)
        {
            return;
        }

        string? path = file.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            await _appSettingsStore.ExportSourcesAsync(Settings.FtpPricelistSources.ToList(), path);
            FtpPanelStatus = $"Экспортировано источников: {Settings.FtpPricelistSources.Count} → {path}";
        }
        catch (Exception ex)
        {
            FtpPanelStatus = $"Ошибка экспорта: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task ImportSourcesAsync(Window? owner)
    {
        if (owner is null)
        {
            return;
        }

        IReadOnlyList<IStorageFile> files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Импорт источников FTP",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("JSON") { Patterns = ["*.json"] },
                new FilePickerFileType("Все файлы") { Patterns = ["*.*"] },
            ],
        });

        IStorageFile? file = files.FirstOrDefault();
        if (file is null)
        {
            return;
        }

        string? path = file.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            IReadOnlyList<FtpPricelistSource> imported = await _appSettingsStore.ImportSourcesAsync(path);
            int added = 0;
            int updated = 0;
            foreach (FtpPricelistSource s in imported)
            {
                FtpPricelistSource? existing = Settings.FtpPricelistSources.FirstOrDefault(x => x.Id == s.Id);
                if (existing is not null)
                {
                    int idx = Settings.FtpPricelistSources.IndexOf(existing);
                    Settings.FtpPricelistSources[idx] = s;
                    updated++;
                }
                else
                {
                    Settings.FtpPricelistSources.Add(s);
                    added++;
                }
            }

            ReapplyValidationHints();
            SyncAllTaskSources();
            await _appSettingsStore.SaveAsync(Settings);
            FtpPanelStatus = $"Импортировано источников: {imported.Count} (новых {added}, обновлено {updated}).";
        }
        catch (Exception ex)
        {
            FtpPanelStatus = $"Ошибка импорта: {ex.Message}";
        }
    }
}
