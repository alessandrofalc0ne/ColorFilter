using ColorFilter.App.ViewModels;
using Wpf.Ui.Controls;

namespace ColorFilter.App;

public partial class MainWindow : FluentWindow
{
    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}