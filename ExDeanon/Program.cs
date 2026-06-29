using Avalonia;
using Avalonia.Threading;
using System;
using System.Text;

namespace ExDeanon;

sealed class Program
{
    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static void Main(string[] args)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            Exception? ex = e.ExceptionObject as Exception ?? new InvalidOperationException(e.ExceptionObject?.ToString());
            StartupCrashLog.Write(ex, "Необработанное исключение (AppDomain)");
        };

        try
        {
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception ex)
        {
            StartupCrashLog.Write(ex,
                "Старт Avalonia не удался — см. текст ниже. Частые причины: нет .NET 8 Desktop на ПК или не скопирована вся папка publish/win-x64.");
            Environment.Exit(1);
        }
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            // Сначала самый совместимый режим окна Windows; затем те же режимы, что по умолчанию у Avalonia.
            .With(new Win32PlatformOptions
            {
                CompositionMode =
                [
                    Win32CompositionMode.RedirectionSurface,
                    Win32CompositionMode.DirectComposition,
                    Win32CompositionMode.WinUIComposition,
                ],
                RenderingMode =
                [
                    Win32RenderingMode.AngleEgl,
                    Win32RenderingMode.Wgl,
                    Win32RenderingMode.Software
                ]
            })
            .WithInterFont()
            .LogToTrace()
            .AfterSetup(_ =>
            {
                Dispatcher.UIThread.UnhandledException += (_, e) =>
                {
                    StartupCrashLog.Write(e.Exception, "UI thread (UnhandledException)");
                };
            });
}
