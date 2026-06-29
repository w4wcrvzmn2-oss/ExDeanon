using Avalonia.Controls;
using Avalonia.Interactivity;
using ExDeanon.ViewModels;

namespace ExDeanon.Views;

public partial class HelpWindow : Window
{
    public HelpWindow()
    {
        InitializeComponent();
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e)
    {
        Close();
    }

    private async void OnExportSourcesClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is HelpWindowViewModel vm)
        {
            await vm.ExportSourcesCommand.ExecuteAsync(this);
        }
    }

    private async void OnImportSourcesClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is HelpWindowViewModel vm)
        {
            await vm.ImportSourcesCommand.ExecuteAsync(this);
        }
    }
}
