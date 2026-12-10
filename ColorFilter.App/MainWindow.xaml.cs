using System.Windows;
using ColorFilter.App.ViewModels;
using ColorFilter.App.Views;
using Wpf.Ui.Controls;

namespace ColorFilter.App;

public partial class MainWindow : FluentWindow
{
    private readonly MainViewModel _viewModel;

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = _viewModel;
    }

    private void OnNewProfileClick(object sender, RoutedEventArgs e)
    {
        var dialog = new NewProfileWindow { Owner = this };
        if (dialog.ShowDialog() == true)
        {
            _viewModel.AddProfile(dialog.ProfileName);
        }
    }

    private void OnDetectExecutableClick(object sender, RoutedEventArgs e)
    {
        var dialog = new ProcessPickerWindow { Owner = this };
        if (dialog.ShowDialog() == true && !string.IsNullOrEmpty(dialog.SelectedExecutable))
        {
            _viewModel.SetTargetExecutable(dialog.SelectedExecutable);
        }
    }
}