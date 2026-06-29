using CommunityToolkit.Mvvm.ComponentModel;

namespace ExDeanon.Models;

/// <summary>Уведомления UI для блока статусов/валидации.</summary>
public partial class FtpPricelistSource
{
    public bool ConfigHintVisible => !string.IsNullOrWhiteSpace(ConfigValidationHint);

    /// <summary>Строка над карточкой: баннер merge или восстановление по сохранённым числам.</summary>
    public string MergeOutcomeDisplayText
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(MergeBanner))
            {
                return MergeBanner.Trim();
            }

            if (MergeAccent == HintAccent.Ok &&
                LastMergeRowCount.HasValue &&
                LastMergePricesAdded.HasValue)
            {
                return $"Готово. Строк {LastMergeRowCount.Value}, цен добавлено {LastMergePricesAdded.Value}.";
            }

            if (MergeAccent == HintAccent.Ok)
            {
                return "Готово.";
            }

            return string.Empty;
        }
    }

    public bool MergeOutcomeLineVisible => !string.IsNullOrWhiteSpace(MergeOutcomeDisplayText);

    /// <summary>Подпись источника в списке подключённых (галочки загрузки): имя → файл → хост.</summary>
    public string LoadListLabel
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(DisplayName))
            {
                return DisplayName.Trim();
            }

            if (IsLocalFileSource && !string.IsNullOrWhiteSpace(LocalDbfPath))
            {
                string file = System.IO.Path.GetFileName(LocalDbfPath.Trim());
                if (!string.IsNullOrWhiteSpace(file))
                {
                    return file;
                }
            }

            if (!IsLocalFileSource && !string.IsNullOrWhiteSpace(Host))
            {
                return Host.Trim();
            }

            return "Источник без названия";
        }
    }

    partial void OnDisplayNameChanged(string value) => OnPropertyChanged(nameof(LoadListLabel));

    partial void OnHostChanged(string value) => OnPropertyChanged(nameof(LoadListLabel));

    partial void OnLocalDbfPathChanged(string value) => OnPropertyChanged(nameof(LoadListLabel));

    partial void OnSourceModeIndexChanged(int value)
    {
        OnPropertyChanged(nameof(LoadListLabel));
        OnPropertyChanged(nameof(IsLocalFileSource));
        OnPropertyChanged(nameof(IsFtpSource));
    }

    partial void OnMergeBannerChanged(string value)
    {
        RaiseMergeOutcomeDeps();
    }

    partial void OnMergeAccentChanged(HintAccent value)
    {
        RaiseMergeOutcomeDeps();
    }

    partial void OnLastMergeRowCountChanged(int? value)
    {
        RaiseMergeOutcomeDeps();
    }

    partial void OnLastMergePricesAddedChanged(int? value)
    {
        RaiseMergeOutcomeDeps();
    }

    partial void OnConfigValidationHintChanged(string value)
    {
        OnPropertyChanged(nameof(ConfigHintVisible));
    }

    private void RaiseMergeOutcomeDeps()
    {
        OnPropertyChanged(nameof(MergeOutcomeDisplayText));
        OnPropertyChanged(nameof(MergeOutcomeLineVisible));
    }
}
