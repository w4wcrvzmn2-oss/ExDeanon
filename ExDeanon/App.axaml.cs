using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Data.Core;
using Avalonia.Data.Core.Plugins;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using ExDeanon.Models;
using ExDeanon.Services;
using ExDeanon.Services.Automation;
using ExDeanon.Services.Ftp;
using ExDeanon.Services.Settings;
using ExDeanon.ViewModels;
using ExDeanon.Views;

namespace ExDeanon;

public partial class App : Application
{
    /// <summary>Истинный выход (через трей) — чтобы закрытие окна не сворачивало, а завершало.</summary>
    internal static bool IsShuttingDown;

    private TrayIcons? _trayIcons;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            DisableAvaloniaDataAnnotationValidation();

            // Окно сворачивается в трей и не завершает приложение; выход — только из меню трея.
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            try
            {
                IFileLoaderService fileLoaderService = new FileLoaderService();
                IExcelParserService excelParserService = new ExcelParserService();
                IPricingService pricingService = new PricingService();
                IExcelExportService excelExportService = new ExcelExportService();
                IAppSettingsStore settingsStore = new JsonAppSettingsStore();
                IFtpCatalogMergeService ftpCatalogMerge = new FtpCatalogMergeService();

                var columnSettings = new DbfColumnSettings();
                settingsStore.LoadIntoAsync(columnSettings).GetAwaiter().GetResult();
                PricingCatalogValidation.RefreshConfigurationHints(columnSettings);

                IAutomationService automation = new AutomationService(
                    columnSettings, ftpCatalogMerge, pricingService, excelExportService);

                desktop.MainWindow = new MainWindow
                {
                    DataContext = new MainWindowViewModel(
                        fileLoaderService,
                        excelParserService,
                        pricingService,
                        excelExportService,
                        columnSettings,
                        settingsStore,
                        ftpCatalogMerge,
                        automation),
                };

                SetupTray(desktop, automation);
                automation.Start();
            }
            catch (Exception ex)
            {
                StartupCrashLog.Write(ex, "Ошибка при создании главного окна или загрузке настроек.");
                Environment.Exit(1);
                return;
            }
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void SetupTray(IClassicDesktopStyleApplicationLifetime desktop, IAutomationService automation)
    {
        void ShowMain()
        {
            if (desktop.MainWindow is { } w)
            {
                w.Show();
                w.WindowState = WindowState.Normal;
                w.Activate();
            }
        }

        WindowIcon? icon = null;
        try
        {
            icon = new WindowIcon(AssetLoader.Open(new Uri("avares://ExDeanon/Assets/app-logo.ico")));
        }
        catch
        {
            // иконка трея не критична
        }

        var showItem = new NativeMenuItem("Показать окно");
        showItem.Click += (_, _) => ShowMain();

        var runItem = new NativeMenuItem("Выполнить все задачи сейчас");
        runItem.Click += async (_, _) => await automation.RunAllEnabledNowAsync();

        var exitItem = new NativeMenuItem("Выход");
        exitItem.Click += (_, _) =>
        {
            IsShuttingDown = true;
            if (_trayIcons is not null)
            {
                foreach (TrayIcon t in _trayIcons)
                {
                    t.IsVisible = false;
                }
            }

            desktop.Shutdown();
        };

        var trayIcon = new TrayIcon
        {
            Icon = icon,
            ToolTipText = "ExDeanon — анализ цен",
            IsVisible = true,
            Menu = new NativeMenu { showItem, runItem, exitItem }
        };
        trayIcon.Clicked += (_, _) => ShowMain();

        _trayIcons = [trayIcon];
        TrayIcon.SetIcons(this, _trayIcons);
    }

    private void DisableAvaloniaDataAnnotationValidation()
    {
        var dataValidationPluginsToRemove =
            BindingPlugins.DataValidators.OfType<DataAnnotationsValidationPlugin>().ToArray();

        foreach (var plugin in dataValidationPluginsToRemove)
        {
            BindingPlugins.DataValidators.Remove(plugin);
        }
    }
}
