using System;
using System.IO;
using System.Linq;
using ExDeanon.Models;

namespace ExDeanon.Services;

public static class PricingCatalogValidation
{
    /// <summary>Подпись источника (как в журнале и колонках сетки).</summary>
    public static string FtpSourceDisplayName(FtpPricelistSource src)
    {
        if (!string.IsNullOrWhiteSpace(src.DisplayName))
        {
            return src.DisplayName.Trim();
        }

        if (src.IsLocalFileSource && !string.IsNullOrWhiteSpace(src.LocalDbfPath))
        {
            string file = Path.GetFileNameWithoutExtension(src.LocalDbfPath.Trim());
            if (!string.IsNullOrWhiteSpace(file))
            {
                return file;
            }
        }

        return string.IsNullOrWhiteSpace(src.Host) ? "FTP" : src.Host.Trim();
    }

    /// <summary>Валидация полей конфигурации (без результатов последнего merge).</summary>
    public static void RefreshConfigurationHints(DbfColumnSettings settings)
    {
        RefreshMainSheetHints(settings);
        foreach (FtpPricelistSource s in settings.FtpPricelistSources)
        {
            RefreshSourceHint(s);
        }
    }

    public static void RefreshMainSheetHints(DbfColumnSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.ProductNameColumn))
        {
            settings.MainSheetValidationHint =
                "Колонка «наименования» главного DBF пустая — добавьте поле перед Process.";
            settings.MainSheetValidationAccent = HintAccent.Warning;
            RefreshMainSheetCard(settings);
            return;
        }

        string[] pcs = settings.PriceColumnsInput.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (pcs.Length == 0 || pcs.All(string.IsNullOrWhiteSpace))
        {
            settings.MainSheetValidationHint =
                "Не указана ни одна колонка цен для локальных DBF (вкладка «Колонки DBF»).";
            settings.MainSheetValidationAccent = HintAccent.Warning;
            RefreshMainSheetCard(settings);
            return;
        }

        settings.MainSheetValidationHint = string.Empty;
        settings.MainSheetValidationAccent = HintAccent.None;
        RefreshMainSheetCard(settings);
    }

    public static void RefreshMainSheetCard(DbfColumnSettings settings)
    {
        settings.MainSheetCardAccentHex = string.IsNullOrWhiteSpace(settings.MainSheetValidationHint)
            ? "#BDBDBD"
            : AccentToHex(HintAccent.Warning);
    }

    public static void RefreshSourceHint(FtpPricelistSource s)
    {
        bool local = s.IsLocalFileSource;
        if (local && string.IsNullOrWhiteSpace(s.LocalDbfPath))
        {
            s.ConfigValidationHint = "Укажите полный путь к DBF (не только папку).";
            s.ConfigValidationAccent = HintAccent.Warning;
            RefreshCardBorder(s);
            return;
        }

        if (!local && string.IsNullOrWhiteSpace(s.Host))
        {
            s.ConfigValidationHint = "Укажите хост FTP.";
            s.ConfigValidationAccent = HintAccent.Warning;
            RefreshCardBorder(s);
            return;
        }

        if (!local && string.IsNullOrWhiteSpace(s.RemoteFileName))
        {
            s.ConfigValidationHint = "Укажите имя файла DBF на FTP.";
            s.ConfigValidationAccent = HintAccent.Warning;
            RefreshCardBorder(s);
            return;
        }

        if (string.IsNullOrWhiteSpace(s.FtpProductNameColumn))
        {
            s.ConfigValidationHint = "Укажите колонку наименования в прайсе поставщика.";
            s.ConfigValidationAccent = HintAccent.Warning;
            RefreshCardBorder(s);
            return;
        }

        bool hasPriceLane = !string.IsNullOrWhiteSpace(s.FtpTradePriceColumn?.Trim())
            || !string.IsNullOrWhiteSpace(s.FtpPriceColumnsInput?.Trim())
            || !string.IsNullOrWhiteSpace(s.FtpTopPriceColumn?.Trim());
        if (!hasPriceLane)
        {
            s.ConfigValidationHint = "Заполните хотя бы одну цену: «Цена в прайсе», «Цены (через ,)» или «Цена Топ».";
            s.ConfigValidationAccent = HintAccent.Warning;
            RefreshCardBorder(s);
            return;
        }

        s.ConfigValidationHint = string.Empty;
        s.ConfigValidationAccent = HintAccent.None;
        RefreshCardBorder(s);
    }

    /// <summary>Рамка карточки: ошибки слияния важнее, затем валидация настроек, затем предупреждения слияния.</summary>
    public static void RefreshCardBorder(FtpPricelistSource s)
    {
        if (s.MergeAccent == HintAccent.Error)
        {
            s.CardAccentHex = AccentToHex(HintAccent.Error);
            return;
        }

        if (!string.IsNullOrWhiteSpace(s.ConfigValidationHint))
        {
            s.CardAccentHex = AccentToHex(HintAccent.Warning);
            return;
        }

        if (s.MergeAccent == HintAccent.Warning)
        {
            s.CardAccentHex = AccentToHex(HintAccent.Warning);
            return;
        }

        if (s.MergeAccent == HintAccent.Ok)
        {
            s.CardAccentHex = AccentToHex(HintAccent.Ok);
            return;
        }

        s.CardAccentHex = "#BDBDBD";
    }

    public static string AccentToHex(HintAccent a) =>
        a switch
        {
            HintAccent.Error => "#C62828",
            HintAccent.Warning => "#F9A825",
            HintAccent.Ok => "#2E7D32",
            _ => "#BDBDBD",
        };
}
