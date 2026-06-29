using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ExDeanon.Models;

namespace ExDeanon.Services.Settings;

public sealed class JsonAppSettingsStore : IAppSettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private static string GetFilePath()
    {
        string dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ExDeanon");
        return Path.Combine(dir, "settings.json");
    }

    private static FtpPricelistSource FromDto(FtpSourceDto s) => new()
    {
        Id = s.Id == default ? Guid.NewGuid() : s.Id,
        DisplayName = s.DisplayName,
        SourceModeIndex = s.SourceModeIndex is 1 ? 1 : 0,
        LocalDbfPath = s.LocalDbfPath ?? string.Empty,
        Host = s.Host,
        Port = s.Port,
        UserName = s.UserName,
        Password = s.Password,
        RemoteDirectory = s.RemoteDirectory,
        RemoteFileName = s.RemoteFileName,
        UsePassive = s.UsePassive,
        UseFtps = s.UseFtps,
        IsFagotTopPriceSource = s.IsFagotTopPriceSource,
        IsEnabledForLoad = s.IsEnabledForLoad,
        DbfEncodingIndex = s.DbfEncodingIndex is >= 0 and <= 2 ? s.DbfEncodingIndex : 0,
        FtpProductNameColumn = s.FtpProductNameColumn,
        FtpProductCodeColumn = s.FtpProductCodeColumn,
        FtpManufacturerColumn = s.FtpManufacturerColumn,
        FtpCountryColumn = s.FtpCountryColumn,
        FtpTopPriceColumn = s.FtpTopPriceColumn,
        FtpTradePriceColumn = s.FtpTradePriceColumn,
        FtpPriceColumnsInput = s.FtpPriceColumnsInput,
        FtpSupplierPriceColumn = s.FtpSupplierPriceColumn,
        SourcePriceAdjustmentInput = s.SourcePriceAdjustmentInput,
        SourcePriceAdjustmentPercent = s.SourcePriceAdjustmentPercent,
        CreatedAtUtc = s.CreatedAtUtc == default ? DateTime.UtcNow : s.CreatedAtUtc
    };

    private static FtpSourceDto ToDto(FtpPricelistSource s) => new()
    {
        Id = s.Id,
        DisplayName = s.DisplayName,
        SourceModeIndex = s.SourceModeIndex,
        LocalDbfPath = s.LocalDbfPath,
        Host = s.Host,
        Port = s.Port,
        UserName = s.UserName,
        Password = s.Password,
        RemoteDirectory = s.RemoteDirectory,
        RemoteFileName = s.RemoteFileName,
        UsePassive = s.UsePassive,
        UseFtps = s.UseFtps,
        IsFagotTopPriceSource = s.IsFagotTopPriceSource,
        IsEnabledForLoad = s.IsEnabledForLoad,
        DbfEncodingIndex = s.DbfEncodingIndex,
        CreatedAtUtc = s.CreatedAtUtc,
        FtpProductNameColumn = s.FtpProductNameColumn,
        FtpProductCodeColumn = s.FtpProductCodeColumn,
        FtpManufacturerColumn = s.FtpManufacturerColumn,
        FtpCountryColumn = s.FtpCountryColumn,
        FtpTopPriceColumn = s.FtpTopPriceColumn,
        FtpTradePriceColumn = s.FtpTradePriceColumn,
        FtpPriceColumnsInput = s.FtpPriceColumnsInput,
        FtpSupplierPriceColumn = s.FtpSupplierPriceColumn,
        SourcePriceAdjustmentInput = s.SourcePriceAdjustmentInput,
        SourcePriceAdjustmentPercent = s.SourcePriceAdjustmentPercent
    };

    /// <summary>Экспорт списка источников FTP в отдельный JSON-файл (для переноса между установками).</summary>
    public async Task ExportSourcesAsync(IReadOnlyList<FtpPricelistSource> sources, string path)
    {
        List<FtpSourceDto> dtos = sources.Select(ToDto).ToList();
        await using FileStream stream = File.Create(path);
        await JsonSerializer.SerializeAsync(stream, dtos, JsonOptions).ConfigureAwait(false);
    }

    /// <summary>Импорт источников FTP из JSON-файла, созданного экспортом.</summary>
    public async Task<IReadOnlyList<FtpPricelistSource>> ImportSourcesAsync(string path)
    {
        string json = await File.ReadAllTextAsync(path).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        List<FtpSourceDto>? dtos = JsonSerializer.Deserialize<List<FtpSourceDto>>(json, JsonOptions);
        return dtos is null ? [] : dtos.Select(FromDto).ToList();
    }

    public async Task LoadIntoAsync(DbfColumnSettings target, CancellationToken cancellationToken = default)
    {
        string path = GetFilePath();
        if (!File.Exists(path))
        {
            return;
        }

        string json;
        try
        {
            json = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
        }
        catch (IOException)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(json))
        {
            try
            {
                File.Delete(path);
            }
            catch
            {
                // файл пустой, но недоступен — дефолтные настройки всё равно подходят для старта
            }

            return;
        }

        AppSettingsDto? dto;
        try
        {
            dto = JsonSerializer.Deserialize<AppSettingsDto>(json, JsonOptions);
        }
        catch (JsonException)
        {
            TryQuarantineUnreadableSettings(path);
            return;
        }

        if (dto is null)
        {
            return;
        }

        target.ProductNameColumn = dto.ProductNameColumn;
        target.ProductCodeColumn = dto.ProductCodeColumn;
        target.TopPriceColumn = dto.TopPriceColumn;
        target.ManufacturerColumn = dto.ManufacturerColumn;
        target.CountryColumn = dto.CountryColumn;
        target.PriceColumnsInput = dto.PriceColumnsInput;
        target.SupplierPriceColumn = dto.SupplierPriceColumn;
        target.UseGlobalMarkup = dto.UseGlobalMarkup;

        target.SavedProductGridColumnWidths.Clear();
        if (dto.ProductGridColumnWidths is not null)
        {
            foreach (KeyValuePair<string, double> kv in dto.ProductGridColumnWidths)
            {
                target.SavedProductGridColumnWidths[kv.Key] = kv.Value;
            }
        }

        target.FtpPricelistSources.Clear();
        foreach (FtpSourceDto s in dto.FtpPricelistSources ?? [])
        {
            target.FtpPricelistSources.Add(FromDto(s));
        }

        target.AutomationTasks.Clear();
        foreach (AutomationTaskDto t in dto.AutomationTasks ?? [])
        {
            var task = new AutomationTask
            {
                Id = t.Id == default ? Guid.NewGuid() : t.Id,
                Name = string.IsNullOrWhiteSpace(t.Name) ? "Задача" : t.Name,
                IsEnabled = t.IsEnabled,
                IntervalMinutes = t.IntervalMinutes < 1 ? 1 : t.IntervalMinutes,
                OutputFolder = t.OutputFolder ?? string.Empty,
                LastRunUtc = t.LastRunUtc
            };

            foreach (AutomationTaskSourceDto ts in t.Sources ?? [])
            {
                task.Sources.Add(new AutomationTaskSource
                {
                    SourceId = ts.SourceId,
                    SourceLabel = ts.SourceLabel,
                    Included = ts.Included,
                    IsOurs = ts.IsOurs,
                    AdjustmentInput = ts.AdjustmentInput ?? string.Empty
                });
            }

            target.AutomationTasks.Add(task);
        }
    }

    /// <summary>Сохраняет битый settings.json как .bak, чтобы приложение могло стартовать и записать новый файл.</summary>
    private static void TryQuarantineUnreadableSettings(string path)
    {
        try
        {
            string bak = $"{path}.corrupt-{DateTime.Now:yyyyMMdd-HHmmss}.bak";
            File.Move(path, bak);
        }
        catch
        {
            try
            {
                File.Delete(path);
            }
            catch
            {
                // файл занят другим процессом — хотя бы не падаем
            }
        }
    }

    public async Task SaveAsync(DbfColumnSettings source, CancellationToken cancellationToken = default)
    {
        string path = GetFilePath();
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var dto = new AppSettingsDto
        {
            ProductNameColumn = source.ProductNameColumn,
            ProductCodeColumn = source.ProductCodeColumn,
            TopPriceColumn = source.TopPriceColumn,
            ManufacturerColumn = source.ManufacturerColumn,
            CountryColumn = source.CountryColumn,
            PriceColumnsInput = source.PriceColumnsInput,
            SupplierPriceColumn = source.SupplierPriceColumn,
            UseGlobalMarkup = source.UseGlobalMarkup,
            ProductGridColumnWidths = new Dictionary<string, double>(source.SavedProductGridColumnWidths),
            FtpPricelistSources = source.FtpPricelistSources.Select(ToDto).ToList(),
            AutomationTasks = source.AutomationTasks.Select(t => new AutomationTaskDto
            {
                Id = t.Id,
                Name = t.Name,
                IsEnabled = t.IsEnabled,
                IntervalMinutes = (int)Math.Max(1m, t.IntervalMinutes),
                OutputFolder = t.OutputFolder,
                LastRunUtc = t.LastRunUtc,
                Sources = t.Sources.Select(ts => new AutomationTaskSourceDto
                {
                    SourceId = ts.SourceId,
                    SourceLabel = ts.SourceLabel,
                    Included = ts.Included,
                    IsOurs = ts.IsOurs,
                    AdjustmentInput = ts.AdjustmentInput
                }).ToList()
            }).ToList()
        };

        await using FileStream stream = File.Create(path);
        await JsonSerializer.SerializeAsync(stream, dto, JsonOptions, cancellationToken).ConfigureAwait(false);
    }
}
