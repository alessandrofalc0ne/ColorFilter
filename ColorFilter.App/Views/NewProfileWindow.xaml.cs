using System.Windows;
using Wpf.Ui.Controls;

namespace ColorFilter.App.Views;

public partial class NewProfileWindow : FluentWindow
{
    public string ProfileName { get; private set; } = string.Empty;

    public NewProfileWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => ProfileNameBox.Focus();
    }

    private void OnCreateClick(object sender, RoutedEventArgs e)
    {
        string trimmed = ProfileNameBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            ProfileNameBox.Focus();
            return;
        }

        ProfileName = trimmed;
        DialogResult = true;
    }
}