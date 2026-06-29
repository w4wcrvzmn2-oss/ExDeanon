using System;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ExDeanon.Models;

/// <summary>
/// Задача автоматизации: по таймеру скачивает прайсы и пишет рекомендованные цены
/// в «наши» DBF (как Process + Одобрить вручную). Несколько задач независимы.
/// </summary>
public partial class AutomationTask : ObservableObject
{
    public Guid Id { get; set; } = Guid.NewGuid();

    [ObservableProperty]
    private string _name = "Новая задача";

    /// <summary>Включена ли задача (тикает по таймеру).</summary>
    [ObservableProperty]
    private bool _isEnabled = true;

    /// <summary>Интервал повтора, минуты (decimal — для биндинга к NumericUpDown, как у Port).</summary>
    [ObservableProperty]
    private decimal _intervalMinutes = 15m;

    /// <summary>
    /// Куда сохранять «наш» прайс после ценообразования (папка, можно сетевую UNC).
    /// Пусто — перезапись исходного файла на месте (с бэкапом).
    /// </summary>
    [ObservableProperty]
    private string _outputFolder = "";

    /// <summary>Прайсы задачи (зеркало подключённых источников + задачные флаги).</summary>
    public ObservableCollection<AutomationTaskSource> Sources { get; } = [];

    // --- runtime ---

    /// <summary>Короткий статус последнего/текущего запуска (для UI).</summary>
    [ObservableProperty]
    private string _statusText = "Ожидание.";

    /// <summary>Время последнего успешного запуска (UTC) — сохраняется.</summary>
    [ObservableProperty]
    private DateTime? _lastRunUtc;

    /// <summary>Идёт ли выполнение прямо сейчас (защита от наложения тиков).</summary>
    [ObservableProperty]
    private bool _isRunning;
}
