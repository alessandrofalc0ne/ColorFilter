using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using Wpf.Ui.Controls;

namespace ColorFilter.App.Views;

public partial class ProcessPickerWindow : FluentWindow
{
    private static readonly HashSet<string> SystemExclusions = new(StringComparer.OrdinalIgnoreCase)
    {
        "svchost.exe", "csrss.exe", "wininit.exe", "services.exe", "lsass.exe",
        "smss.exe", "winlogon.exe", "dwm.exe", "explorer.exe", "taskhostw.exe",
        "runtimebroker.exe", "searchhost.exe", "sihost.exe", "ctfmon.exe",
        "conhost.exe", "fontdrvhost.exe", "spoolsv.exe", "dllhost.exe",
        "wudfhost.exe", "audiodg.exe", "msedgewebview2.exe", "system.exe",
        "idle.exe", "registry.exe", "colorfilter.exe", "colorfilter.app.exe"
    };

    private List<string> _allProcesses = new();

    public string? SelectedExecutable { get; private set; }

    public ProcessPickerWindow()
    {
        InitializeComponent();
        RefreshProcesses();
        Loaded += (_, _) => SearchBox.Focus();
    }

    private void RefreshProcesses()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (Process proc in Process.GetProcesses())
        {
            try
            {
                string exeName = proc.ProcessName + ".exe";
                if (!SystemExclusions.Contains(exeName))
                {
                    names.Add(exeName);
                }
            }
            catch
            {
                // Ignore processes that exited mid-enumeration
            }
            finally
            {
                proc.Dispose();
            }
        }

        _allProcesses = names.OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        string query = SearchBox.Text.Trim();

        ProcessListBox.ItemsSource = string.IsNullOrEmpty(query)
            ? _allProcesses
            : _allProcesses.Where(p => p.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    private void OnSearchTextChanged(object sender, TextChangedEventArgs e) => ApplyFilter();

    private void OnRefreshClick(object sender, RoutedEventArgs e) => RefreshProcesses();

    private void OnProcessDoubleClick(object sender, MouseButtonEventArgs e) => ConfirmSelection();

    private void OnSelectClick(object sender, RoutedEventArgs e) => ConfirmSelection();

    private void ConfirmSelection()
    {
        if (ProcessListBox.SelectedItem is string exeName)
        {
            SelectedExecutable = exeName;
            DialogResult = true;
        }
    }

    private void OnBrowseClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Select game executable",
            Filter = "Windows Executables (*.exe)|*.exe"
        };

        if (dialog.ShowDialog(this) == true)
        {
            SelectedExecutable = Path.GetFileName(dialog.FileName);
            DialogResult = true;
        }
    }
}