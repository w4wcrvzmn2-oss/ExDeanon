using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Interactivity;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ExDeanon.Models;
using ExDeanon.Services;
using ExDeanon.ViewModels;

namespace ExDeanon.Views;

public partial class MainWindow : Window
{
    private MainWindowViewModel? _vm;
    private readonly List<string> _productGridBindingPaths = [];
    private readonly List<ColumnBandMeta> _columnBandMetas = [];
    private readonly List<ScrollViewer> _gridScrollViewers = [];
    private bool _bandCanvasPinned;
    private DispatcherTimer? _bandHeaderLayoutRefreshTimer;

    public MainWindow()
    {
        InitializeComponent();

        TransparencyLevelHint = [WindowTransparencyLevel.None];
        Background = new SolidColorBrush(Color.Parse("#FAFAFA"));

        DataContextChanged += OnDataContextChanged;
        Loaded += (_, _) =>
        {
            RebuildProductDataGridColumns();
            HookGridScrollViewer();
        };

        // Нельзя пересоздавать визуал полос синхронно из LayoutUpdated — на macOS это «Infinite layout loop».
        ProductDataGrid.LayoutUpdated += (_, _) => ScheduleBandHeaderCanvasRefreshDebounced();
    }

    /// <summary>Отложенное обновление полос заголовков (после раскладки DataGrid).</summary>
    private void ScheduleBandHeaderCanvasRefreshDebounced()
    {
        if (_bandHeaderLayoutRefreshTimer is null)
        {
            _bandHeaderLayoutRefreshTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(48) };
            _bandHeaderLayoutRefreshTimer.Tick += (_, _) =>
            {
                _bandHeaderLayoutRefreshTimer!.Stop();
                try
                {
                    HookGridScrollViewer();
                    UpdateBandHeaderCanvas();
                }
                catch
                {
                    // см. комментарий в UpdateBandHeaderCanvas
                }
            };
        }

        _bandHeaderLayoutRefreshTimer.Stop();
        _bandHeaderLayoutRefreshTimer.Start();
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        SaveProductGridColumnWidths();
        _vm?.PersistSettingsToDisk();

        // Крестик окна — не выход, а сворачивание в трей (задачи продолжают работать в фоне).
        // Настоящий выход — из меню трея (App.IsShuttingDown).
        if (!ExDeanon.App.IsShuttingDown)
        {
            e.Cancel = true;
            Hide();
            return;
        }

        base.OnClosing(e);
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_vm is not null)
        {
            _vm.ProductGridLayoutChanged -= OnProductGridLayoutChanged;
        }

        _vm = DataContext as MainWindowViewModel;
        if (_vm is not null)
        {
            _vm.ProductGridLayoutChanged += OnProductGridLayoutChanged;
        }

        RebuildProductDataGridColumns();
    }

    private void OnProductGridLayoutChanged(object? sender, EventArgs e)
    {
        RebuildProductDataGridColumns();
    }

    private void RebuildProductDataGridColumns()
    {
        if (ProductDataGrid is null)
        {
            return;
        }

        ProductDataGrid.Columns.Clear();
        _productGridBindingPaths.Clear();
        _columnBandMetas.Clear();

        void Add(string band, string subHeader, string path, string bandColorHex, int width = 96)
        {
            if (_vm?.ColumnSettings.SavedProductGridColumnWidths.TryGetValue(path, out double savedWidth) ==
                true &&
                savedWidth >= 24)
            {
                width = (int)Math.Round(savedWidth);
            }

            var binding = new Binding(path);
            if (IsMoneyProperty(path))
            {
                // Приводим цены к читаемому виду: разделители тысяч, до 2 знаков после запятой.
                binding.StringFormat = "{0:#,0.##}";
            }

            var col = new DataGridTextColumn
            {
                Header = subHeader,
                Width = new DataGridLength(width),
                Binding = binding,
                IsReadOnly = true
            };
            ProductDataGrid.Columns.Add(col);
            _productGridBindingPaths.Add(path);
            _columnBandMetas.Add(new ColumnBandMeta(band, bandColorHex));
        }

        Add("ФАГОТ", "Код", nameof(ProductGridRow.ProductCode), "#2E3A87", 100);
        Add("ФАГОТ", "Топ", nameof(ProductGridRow.TopPrice), "#2E3A87", 88);
        Add("ФАГОТ", "Наименование", nameof(ProductGridRow.ProductName), "#2E3A87", 200);
        Add("ФАГОТ", "Производитель", nameof(ProductGridRow.Manufacturer), "#2E3A87", 120);
        Add("ФАГОТ", "Страна", nameof(ProductGridRow.Country), "#2E3A87", 90);
        Add("РЕЗУЛЬТАТ", "Rec цена", nameof(ProductGridRow.RecommendedPrice), "#2F6F59", 88);
        Add("ФАГОТ", "Наша цена", nameof(ProductGridRow.FagotPrice), "#2E3A87", 100);
        Add("ФАГОТ", "Руб", nameof(ProductGridRow.FagotRub), "#2E3A87", 72);

        IReadOnlyList<string> ftpHeaders = _vm?.FtpColumnHeaders ?? Array.Empty<string>();
        for (int i = 0; i < ftpHeaders.Count && i < ProductGridBuilder.MaxFtpSlots; i++)
        {
            string label = string.IsNullOrWhiteSpace(ftpHeaders[i]) ? $"FTP {i + 1}" : ftpHeaders[i];
            Add(label, "Цена", FtpPriceProperty(i), "#5A3A6E", 100);
            Add(label, "Руб", FtpRubProperty(i), "#5A3A6E", 120);
        }

        UpdateBandHeaderCanvas();
        HookGridScrollViewer();
    }

    /// <summary>
    /// Перед сохранением настроек — текущая ширина колонки (пиксели).
    /// </summary>
    private static double GetPersistableColumnWidth(DataGridColumn column)
    {
        DataGridLength w = column.Width;
        if (w.IsAbsolute && double.IsFinite(w.Value) && w.Value >= 24)
        {
            return w.Value;
        }

        double aw = column.ActualWidth;
        if (double.IsFinite(aw) && aw >= 24)
        {
            return aw;
        }

        return 24;
    }

    private void SaveProductGridColumnWidths()
    {
        if (_vm is null || ProductDataGrid is null || _productGridBindingPaths.Count == 0)
        {
            return;
        }

        for (int i = 0; i < ProductDataGrid.Columns.Count && i < _productGridBindingPaths.Count; i++)
        {
            DataGridColumn col = ProductDataGrid.Columns[i];
            double pw = GetPersistableColumnWidth(col);
            if (pw >= 24)
            {
                _vm.ColumnSettings.SavedProductGridColumnWidths[_productGridBindingPaths[i]] = pw;
            }
        }
    }

    private static string FtpPriceProperty(int index) => index switch
    {
        0 => nameof(ProductGridRow.Ftp0Price),
        1 => nameof(ProductGridRow.Ftp1Price),
        2 => nameof(ProductGridRow.Ftp2Price),
        3 => nameof(ProductGridRow.Ftp3Price),
        4 => nameof(ProductGridRow.Ftp4Price),
        5 => nameof(ProductGridRow.Ftp5Price),
        6 => nameof(ProductGridRow.Ftp6Price),
        7 => nameof(ProductGridRow.Ftp7Price),
        _ => nameof(ProductGridRow.Ftp0Price)
    };

    private static string FtpRubProperty(int index) => index switch
    {
        0 => nameof(ProductGridRow.Ftp0Rub),
        1 => nameof(ProductGridRow.Ftp1Rub),
        2 => nameof(ProductGridRow.Ftp2Rub),
        3 => nameof(ProductGridRow.Ftp3Rub),
        4 => nameof(ProductGridRow.Ftp4Rub),
        5 => nameof(ProductGridRow.Ftp5Rub),
        6 => nameof(ProductGridRow.Ftp6Rub),
        7 => nameof(ProductGridRow.Ftp7Rub),
        _ => nameof(ProductGridRow.Ftp0Rub)
    };

    private static bool IsMoneyProperty(string path)
    {
        return path == nameof(ProductGridRow.TopPrice) ||
               path == nameof(ProductGridRow.RecommendedPrice) ||
               path == nameof(ProductGridRow.FagotPrice) ||
               path == nameof(ProductGridRow.Ftp0Price) ||
               path == nameof(ProductGridRow.Ftp1Price) ||
               path == nameof(ProductGridRow.Ftp2Price) ||
               path == nameof(ProductGridRow.Ftp3Price) ||
               path == nameof(ProductGridRow.Ftp4Price) ||
               path == nameof(ProductGridRow.Ftp5Price) ||
               path == nameof(ProductGridRow.Ftp6Price) ||
               path == nameof(ProductGridRow.Ftp7Price);
    }

    private void HookGridScrollViewer()
    {
        if (ProductDataGrid is null)
        {
            return;
        }

        List<ScrollViewer> viewers = ProductDataGrid.GetVisualDescendants().OfType<ScrollViewer>().Distinct().ToList();
        if (viewers.Count == 0)
        {
            return;
        }

        bool changed = _gridScrollViewers.Count != viewers.Count ||
                       _gridScrollViewers.Except(viewers).Any();
        if (!changed)
        {
            ApplyBandHeaderOffset(GetCurrentHorizontalOffset());
            return;
        }

        foreach (ScrollViewer old in _gridScrollViewers)
        {
            old.ScrollChanged -= OnGridScrollChanged;
        }

        _gridScrollViewers.Clear();
        _gridScrollViewers.AddRange(viewers);

        foreach (ScrollViewer sv in _gridScrollViewers)
        {
            sv.ScrollChanged += OnGridScrollChanged;
        }

        ApplyBandHeaderOffset(GetCurrentHorizontalOffset());
    }

    private void OnGridScrollChanged(object? sender, ScrollChangedEventArgs e)
    {
        ApplyBandHeaderOffset(GetCurrentHorizontalOffset());
    }

    private double GetCurrentHorizontalOffset()
    {
        if (ProductDataGrid is null)
        {
            return 0;
        }

        // На Windows в разных темах фактический источник скролла может быть как ScrollViewer,
        // так и горизонтальный ScrollBar внутри шаблона DataGrid.
        double fromViewers = ProductDataGrid
            .GetVisualDescendants()
            .OfType<ScrollViewer>()
            .Select(v => v.Offset.X)
            .DefaultIfEmpty(0)
            .Max();

        double fromBars = ProductDataGrid
            .GetVisualDescendants()
            .OfType<ScrollBar>()
            .Where(b => b.Orientation == Orientation.Horizontal)
            .Select(b => b.Value)
            .DefaultIfEmpty(0)
            .Max();

        return Math.Max(fromViewers, fromBars);
    }

    private void ApplyBandHeaderOffset(double xOffset)
    {
        if (BandHeaderCanvas is null)
        {
            return;
        }

        BandHeaderCanvas.RenderTransform = new TranslateTransform(-xOffset, 0);
    }

    private void UpdateBandHeaderCanvas()
    {
        try
        {
            if (BandHeaderCanvas is null || ProductDataGrid is null)
            {
                return;
            }

            if (_columnBandMetas.Count == 0 || ProductDataGrid.Columns.Count != _columnBandMetas.Count)
            {
                BandHeaderCanvas.Children.Clear();
                return;
            }

            if (!_bandCanvasPinned)
            {
                BandHeaderCanvas.HorizontalAlignment = HorizontalAlignment.Left;
                _bandCanvasPinned = true;
            }

            BandHeaderCanvas.Children.Clear();

            double x = 0;
            int i = 0;
            while (i < _columnBandMetas.Count)
            {
                ColumnBandMeta current = _columnBandMetas[i];
                int start = i;
                double width = 0;
                while (i < _columnBandMetas.Count && _columnBandMetas[i].BandTitle == current.BandTitle)
                {
                    width += Math.Max(GetPersistableColumnWidth(ProductDataGrid.Columns[i]), 24);
                    i++;
                }

                var border = new Border
                {
                    Width = width,
                    Height = 28,
                    Background = new SolidColorBrush(Color.Parse(current.BandColorHex)),
                    BorderBrush = new SolidColorBrush(Color.Parse("#C8C8C8")),
                    BorderThickness = new Thickness(start == 0 ? 1 : 0, 0, 1, 0)
                };

                border.Child = new TextBlock
                {
                    Text = current.BandTitle,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = Brushes.White,
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(6, 0)
                };

                Canvas.SetLeft(border, x);
                Canvas.SetTop(border, 0);
                BandHeaderCanvas.Children.Add(border);
                x += width;
            }

            BandHeaderCanvas.Width = x;
            ApplyBandHeaderOffset(GetCurrentHorizontalOffset());
        }
        catch
        {
            if (BandHeaderCanvas is not null)
            {
                BandHeaderCanvas.Children.Clear();
            }
        }
    }

    private readonly record struct ColumnBandMeta(string BandTitle, string BandColorHex);

    private void OnClearSearchClick(object? sender, RoutedEventArgs e)
    {
        if (_vm is not null)
        {
            _vm.SearchText = string.Empty;
        }
    }

    private void OnHelpClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
        {
            vm.OpenHelpCommand.Execute(this);
        }
    }

    private async void OnLoadFilesClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
        {
            await vm.LoadFilesCommand.ExecuteAsync(this);
        }
    }

    private async void OnProcessClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
        {
            await vm.ProcessCommand.ExecuteAsync(this);
        }
    }

    private async void OnApproveClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
        {
            await vm.ApproveCommand.ExecuteAsync(this);
        }
    }

    private async void OnCopySelectedLogsClick(object? sender, RoutedEventArgs e)
    {
        await CopySelectedLogsToClipboardAsync();
    }

    private async void OnCopyAllLogsClick(object? sender, RoutedEventArgs e)
    {
        if (_vm is null || _vm.Logs.Count == 0)
        {
            return;
        }

        await CopyTextToClipboardAsync(string.Join(Environment.NewLine, _vm.Logs));
    }

    private void OnClearLogsClick(object? sender, RoutedEventArgs e)
    {
        if (_vm is null)
        {
            return;
        }

        _vm.ClearLogsCommand.Execute(null);
    }

    private async void OnExportLogsClick(object? sender, RoutedEventArgs e)
    {
        if (_vm is null)
        {
            return;
        }

        await _vm.ExportLogsCommand.ExecuteAsync(this);
    }

    private async void OnLogsListBoxKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control) && e.Key == Key.C)
        {
            await CopySelectedLogsToClipboardAsync();
            e.Handled = true;
        }
    }

    private async Task CopySelectedLogsToClipboardAsync()
    {
        if (LogsListBox is null)
        {
            return;
        }

        IEnumerable<string> selected = LogsListBox.SelectedItems?
            .OfType<string>()
            .Where(s => !string.IsNullOrWhiteSpace(s)) ?? Enumerable.Empty<string>();
        List<string> lines = selected.ToList();
        if (lines.Count == 0)
        {
            return;
        }

        await CopyTextToClipboardAsync(string.Join(Environment.NewLine, lines));
    }

    private async Task CopyTextToClipboardAsync(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        TopLevel? top = TopLevel.GetTopLevel(this);
        if (top?.Clipboard is not null)
        {
            await top.Clipboard.SetTextAsync(text);
        }
    }
}
