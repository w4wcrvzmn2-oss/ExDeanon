using System;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ExDeanon.Models;

/// <summary>
/// Один прайс в составе задачи автоматизации: ссылка на подключённый источник
/// (<see cref="FtpPricelistSource"/>) плюс настройки именно для этой задачи.
/// </summary>
public partial class AutomationTaskSource : ObservableObject
{
    /// <summary>Id подключённого источника (<see cref="FtpPricelistSource.Id"/>).</summary>
    public Guid SourceId { get; set; }

    /// <summary>Подпись источника — копия для отображения (обновляется при синхронизации).</summary>
    [ObservableProperty]
    private string _sourceLabel = "";

    /// <summary>Участвует ли источник в этой задаче.</summary>
    [ObservableProperty]
    private bool _included = true;

    /// <summary>Это наш прайс (наш прайс) в рамках этой задачи — в него пишутся рекомендованные цены.</summary>
    [ObservableProperty]
    private bool _isOurs;

    /// <summary>Наценка/корректировка % для этого прайса в этой задаче (как на вкладке FTP: "7", "&amp;", "+5").</summary>
    [ObservableProperty]
    private string _adjustmentInput = "";
}
