using System;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ExDeanon.Models;

/// <summary>
/// Источник прайса DBF: либо FTP, либо локальный/сетевой путь.
/// </summary>
public partial class FtpPricelistSource : ObservableObject
{
    [ObservableProperty]
    private string _displayName = "";

    [ObservableProperty]
    private string _host = "";

    [ObservableProperty]
    private decimal _port = 21;

    [ObservableProperty]
    private string _userName = "";

    [ObservableProperty]
    private string _password = "";

    [ObservableProperty]
    private string _remoteDirectory = "/";

    [ObservableProperty]
    private string _remoteFileName = "price.dbf";

    [ObservableProperty]
    private bool _usePassive = true;

    [ObservableProperty]
    private bool _useFtps;

    /// <summary>0 = FTP, 1 = локальный/сетевой файл DBF.</summary>
    [ObservableProperty]
    private int _sourceModeIndex;

    /// <summary>Полный путь к DBF (локальный или сетевой), если источник не FTP.</summary>
    [ObservableProperty]
    private string _localDbfPath = "";

    /// <summary>Прайс Фагот с FTP: колонка «Топ · цена» в основной таблице берётся отсюда (по наименованию).</summary>
    [ObservableProperty]
    private bool _isFagotTopPriceSource;

    /// <summary>Галочка «загружать при Process». Снятая — источник не грузится, но остаётся в списке.</summary>
    [ObservableProperty]
    private bool _isEnabledForLoad = true;

    /// <summary>Как читать строки в DBF: 0 = DOS-866, 1 = Windows-1251, 2 = UTF-8.</summary>
    [ObservableProperty]
    private int _dbfEncodingIndex;

    [ObservableProperty]
    private string _ftpProductNameColumn = "NAME";

    [ObservableProperty]
    private string _ftpProductCodeColumn = "";

    [ObservableProperty]
    private string _ftpManufacturerColumn = "";

    [ObservableProperty]
    private string _ftpCountryColumn = "";

    [ObservableProperty]
    private string _ftpTopPriceColumn = "";

    /// <summary>Колонка цены в прайсе этого поставщика (их розничная/прайсовая цена).</summary>
    [ObservableProperty]
    private string _ftpTradePriceColumn = "";

    [ObservableProperty]
    private string _ftpPriceColumnsInput = "";

    [ObservableProperty]
    private string _ftpSupplierPriceColumn = "";

    /// <summary>Индивидуальная корректировка цены источника в %, например -7 или +5.</summary>
    [ObservableProperty]
    private decimal _sourcePriceAdjustmentPercent;

    /// <summary>Пользовательский ввод корректировки: "&amp;" = -7%, также можно "+7", "-3.5", "10%".</summary>
    [ObservableProperty]
    private string _sourcePriceAdjustmentInput = "";

    /// <summary>Стабильный идентификатор источника (для ссылок из задач автоматизации).</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Время добавления профиля (UTC).</summary>
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    /// <summary>Итог последнего объединения (Process / Обновить в Справке).</summary>
    [ObservableProperty]
    private HintAccent _mergeAccent;

    /// <summary>Человеческое пояснение по источнику после слияния.</summary>
    [ObservableProperty]
    private string _mergeBanner = "";

    /// <summary>Подсказка по ошибкам в настройке карточки.</summary>
    [ObservableProperty]
    private HintAccent _configValidationAccent;

    /// <summary>Текст валидации настроек (пустой = ок).</summary>
    [ObservableProperty]
    private string _configValidationHint = "";

    /// <summary>Цвет рамки карточки источника (hex).</summary>
    [ObservableProperty]
    private string _cardAccentHex = "#BDBDBD";

    /// <summary>Последний успешный разбор строк (для подписи над карточкой).</summary>
    [ObservableProperty]
    private int? _lastMergeRowCount;

    /// <summary>Сколько цен добавлено в расчёт при последнем merge.</summary>
    [ObservableProperty]
    private int? _lastMergePricesAdded;

    public bool IsLocalFileSource => SourceModeIndex == 1;

    /// <summary>Источник — FTP (а не локальный файл). Для скрытия неуместных полей в карточке.</summary>
    public bool IsFtpSource => SourceModeIndex == 0;

    public FtpDbfEncodingOption EncodingOption =>
        DbfEncodingIndex switch
        {
            1 => FtpDbfEncodingOption.Windows1251,
            2 => FtpDbfEncodingOption.Utf8,
            _ => FtpDbfEncodingOption.Dos866,
        };

    /// <summary>Дубликат источника для UI: новый Id, копия всех настроек (включая включённость/наценку).</summary>
    public FtpPricelistSource DuplicateNew()
    {
        FtpPricelistSource c = CloneForRun();
        c.Id = Guid.NewGuid();
        c.CreatedAtUtc = DateTime.UtcNow;
        c.IsEnabledForLoad = IsEnabledForLoad;
        c.IsFagotTopPriceSource = IsFagotTopPriceSource;
        c.SourcePriceAdjustmentInput = SourcePriceAdjustmentInput;
        c.SourcePriceAdjustmentPercent = SourcePriceAdjustmentPercent;
        return c;
    }

    /// <summary>Копия только конфигурации (без UI/статусов) — для фонового прогона задачи.</summary>
    public FtpPricelistSource CloneForRun() => new()
    {
        Id = Id,
        DisplayName = DisplayName,
        SourceModeIndex = SourceModeIndex,
        LocalDbfPath = LocalDbfPath,
        Host = Host,
        Port = Port,
        UserName = UserName,
        Password = Password,
        RemoteDirectory = RemoteDirectory,
        RemoteFileName = RemoteFileName,
        UsePassive = UsePassive,
        UseFtps = UseFtps,
        DbfEncodingIndex = DbfEncodingIndex,
        FtpProductNameColumn = FtpProductNameColumn,
        FtpProductCodeColumn = FtpProductCodeColumn,
        FtpManufacturerColumn = FtpManufacturerColumn,
        FtpCountryColumn = FtpCountryColumn,
        FtpTopPriceColumn = FtpTopPriceColumn,
        FtpTradePriceColumn = FtpTradePriceColumn,
        FtpPriceColumnsInput = FtpPriceColumnsInput,
        FtpSupplierPriceColumn = FtpSupplierPriceColumn,
    };
}
