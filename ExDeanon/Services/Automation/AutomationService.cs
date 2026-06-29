using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using ExDeanon.Models;
using ExDeanon.Services.Ftp;

namespace ExDeanon.Services.Automation;

/// <summary>
/// Фоновый планировщик задач. Один общий таймер (15 c) проверяет, у какой задачи
/// пришло время запуска. Локальные файлы открываются ТОЛЬКО в момент выполнения задачи
/// (через снапшот в FtpCatalogMergeService) — между запусками файлы не трогаются,
/// чтобы их мог свободно перезаписывать внешний загрузчик (xStarter).
/// </summary>
public sealed class AutomationService : IAutomationService
{
    private readonly DbfColumnSettings _settings;
    private readonly IFtpCatalogMergeService _merge;
    private readonly IPricingService _pricing;
    private readonly IExcelExportService _export;

    private DispatcherTimer? _timer;
    private readonly Dictionary<Guid, DateTime> _nextRunByTask = new();

    public event Action<string>? Log;

    public AutomationService(
        DbfColumnSettings settings,
        IFtpCatalogMergeService merge,
        IPricingService pricing,
        IExcelExportService export)
    {
        _settings = settings;
        _merge = merge;
        _pricing = pricing;
        _export = export;
    }

    public void Start()
    {
        if (_timer is not null)
        {
            return;
        }

        DateTime now = DateTime.UtcNow;
        foreach (AutomationTask t in _settings.AutomationTasks)
        {
            _nextRunByTask[t.Id] = now.AddMinutes(MinutesOf(t));
        }

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
        Emit($"Автоматизация запущена. Задач: {_settings.AutomationTasks.Count}.");
    }

    public void Stop()
    {
        _timer?.Stop();
        _timer = null;
    }

    private void Tick()
    {
        DateTime now = DateTime.UtcNow;
        foreach (AutomationTask task in _settings.AutomationTasks.ToList())
        {
            if (!task.IsEnabled || task.IsRunning)
            {
                continue;
            }

            if (!_nextRunByTask.TryGetValue(task.Id, out DateTime next))
            {
                _nextRunByTask[task.Id] = now.AddMinutes(MinutesOf(task));
                continue;
            }

            if (now >= next)
            {
                _nextRunByTask[task.Id] = now.AddMinutes(MinutesOf(task));
                _ = RunTaskNowAsync(task);
            }
        }
    }

    public async Task RunAllEnabledNowAsync()
    {
        foreach (AutomationTask t in _settings.AutomationTasks.Where(t => t.IsEnabled).ToList())
        {
            await RunTaskNowAsync(t);
        }
    }

    public async Task RunTaskNowAsync(AutomationTask task)
    {
        if (task.IsRunning)
        {
            return;
        }

        // План строим на UI-потоке (читаем коллекции UI), выполнение — в фоне.
        RunPlan? plan = BuildPlan(task);
        if (plan is null)
        {
            Emit($"[{task.Name}] Нет включённых прайсов — пропуск.");
            return;
        }

        task.IsRunning = true;
        task.StatusText = "Выполняется…";
        try
        {
            await Task.Run(() => ExecutePlanAsync(plan));
            task.LastRunUtc = DateTime.UtcNow;
            task.StatusText = $"Готово в {DateTime.Now:HH:mm:ss}.";
        }
        catch (Exception ex)
        {
            task.StatusText = $"Ошибка: {ex.Message}";
            Emit($"[{task.Name}] Ошибка: {ex.Message}");
        }
        finally
        {
            task.IsRunning = false;
            _nextRunByTask[task.Id] = DateTime.UtcNow.AddMinutes(MinutesOf(task));
        }
    }

    private async Task ExecutePlanAsync(RunPlan plan)
    {
        var progress = new Progress<string>(m => Emit($"[{plan.TaskName}] {m}"));

        IReadOnlyList<PriceRecord> records = await _merge.MergeAsync(plan.RunSettings, progress, CancellationToken.None);
        Emit($"[{plan.TaskName}] Записей цен для расчёта: {records.Count}.");
        if (records.Count == 0)
        {
            Emit($"[{plan.TaskName}] Нет данных — запись пропущена.");
            return;
        }

        PricingReport report = _pricing.BuildUpdatedPrices(records, useGlobalMarkupMode: false);
        Emit($"[{plan.TaskName}] Позиций в отчёте: {report.Rows.Count}.");

        if (plan.OursSources.Count == 0)
        {
            Emit($"[{plan.TaskName}] Не отмечен ни один «наш» прайс — некуда записывать цены.");
            return;
        }

        int writtenFiles = 0;
        foreach (FtpPricelistSource src in plan.OursSources)
        {
            string label = src.LoadListLabel;
            string? path = src.IsLocalFileSource ? src.LocalDbfPath?.Trim() : null;
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                Emit($"[{plan.TaskName}] «{label}»: наш прайс без локального пути к DBF — запись пропущена (FTP-запись не поддерживается).");
                continue;
            }

            IReadOnlyList<string> priceColumns = ResolveWriteColumns(src);
            if (priceColumns.Count == 0)
            {
                Emit($"[{plan.TaskName}] «{label}»: не задана колонка цены для записи (Цена Топ / Цена в прайсе / Цены).");
                continue;
            }

            string? codeCol = string.IsNullOrWhiteSpace(src.FtpProductCodeColumn) ? null : src.FtpProductCodeColumn.Trim();
            int codePage = FtpEncodingHelper.GetEncoding(src.EncodingOption).CodePage;

            // Папка вывода задана — сохраняем приценённый файл туда (исходник не трогаем),
            // иначе перезапись на месте.
            string? destination = string.IsNullOrWhiteSpace(plan.OutputFolder)
                ? null
                : Path.Combine(plan.OutputFolder, Path.GetFileName(path));

            FagotUpdateResult result = await _export.ApplyFagotSupplementInPlaceAsync(
                path,
                priceColumns,
                src.FtpProductNameColumn.Trim(),
                codeCol,
                codePage,
                report.Rows,
                r => r.FinalPrice,
                destination);

            if (result.Success)
            {
                writtenFiles++;
                string where = string.IsNullOrWhiteSpace(destination) ? "на месте" : destination;
                string backupNote = string.IsNullOrWhiteSpace(result.BackupPath) ? string.Empty : $" Backup: {result.BackupPath}";
                Emit($"[{plan.TaskName}] «{label}»: обновлено {result.UpdatedRows} из {result.TotalRows}. Куда: {where}.{backupNote}");
            }
            else
            {
                Emit($"[{plan.TaskName}] «{label}»: ошибка записи — {result.ErrorMessage}");
            }
        }

        Emit($"[{plan.TaskName}] Готово. Обновлено файлов: {writtenFiles} из {plan.OursSources.Count}.");
    }

    /// <summary>Колонки DBF, в которые писать рекомендованную цену (Топ → Цена в прайсе → Цены).</summary>
    private static IReadOnlyList<string> ResolveWriteColumns(FtpPricelistSource s)
    {
        var cols = new List<string>();
        if (!string.IsNullOrWhiteSpace(s.FtpTopPriceColumn))
        {
            cols.Add(s.FtpTopPriceColumn.Trim());
        }

        if (!string.IsNullOrWhiteSpace(s.FtpTradePriceColumn))
        {
            cols.Add(s.FtpTradePriceColumn.Trim());
        }

        cols.AddRange((s.FtpPriceColumnsInput ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

        return cols.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private RunPlan? BuildPlan(AutomationTask task)
    {
        Dictionary<Guid, FtpPricelistSource> byId = _settings.FtpPricelistSources.ToDictionary(s => s.Id);

        List<AutomationTaskSource> included = task.Sources
            .Where(s => s.Included && byId.ContainsKey(s.SourceId))
            .ToList();

        // Если в задаче явно не отмечен ни один «наш» — берём источники с глобальным
        // флагом карточки «Прайс Фагот (Топ)». Так задача работает «из коробки».
        bool anyExplicitOurs = included.Any(s => s.IsOurs);

        var run = new DbfColumnSettings();
        var ours = new List<FtpPricelistSource>();

        foreach (AutomationTaskSource ts in included)
        {
            FtpPricelistSource orig = byId[ts.SourceId];
            bool effectiveOurs = anyExplicitOurs ? ts.IsOurs : orig.IsFagotTopPriceSource;

            FtpPricelistSource clone = orig.CloneForRun();
            clone.IsFagotTopPriceSource = effectiveOurs;
            // Пустая задачная наценка — берём корректировку из карточки источника.
            clone.SourcePriceAdjustmentInput = string.IsNullOrWhiteSpace(ts.AdjustmentInput)
                ? orig.SourcePriceAdjustmentInput
                : ts.AdjustmentInput;
            clone.SourcePriceAdjustmentPercent = 0m; // merge сам разберёт из ввода
            clone.IsEnabledForLoad = true;

            run.FtpPricelistSources.Add(clone);
            if (effectiveOurs)
            {
                ours.Add(clone);
            }
        }

        if (run.FtpPricelistSources.Count == 0)
        {
            return null;
        }

        return new RunPlan(run, ours, task.Name, (task.OutputFolder ?? string.Empty).Trim());
    }

    private static int MinutesOf(AutomationTask t) => (int)Math.Max(1m, t.IntervalMinutes);

    private void Emit(string message)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            Log?.Invoke(message);
        }
        else
        {
            Dispatcher.UIThread.Post(() => Log?.Invoke(message));
        }
    }

    private sealed record RunPlan(
        DbfColumnSettings RunSettings,
        List<FtpPricelistSource> OursSources,
        string TaskName,
        string OutputFolder);
}
