using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using StarlightCode.Models;
using StarlightCode.Services;
using StarlightCode.Services.Tools;
using Windows.Storage;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace StarlightCode.Views;

public sealed partial class ToolsPage : Page
{
    private readonly AppServices _services = App.Services;
    private readonly Dictionary<string, ToggleSwitch> _toolSwitches = new();
    private bool _suppressEvents;

    public ToolsPage()
    {
        InitializeComponent();
        Loaded += ToolsPage_Loaded;
    }

    private void ToolsPage_Loaded(object sender, RoutedEventArgs e)
    {
        _suppressEvents = true;
        ToolsEnabledSwitch.IsOn = _services.Settings.ToolsEnabled;
        ConfirmToolSwitch.IsOn = _services.Settings.RequireToolConfirmation;
        MaxRoundsBox.Text = _services.Settings.MaxToolRounds.ToString();
        MaxOutputBox.Text = _services.Settings.MaxToolOutputChars.ToString();
        WorkingDirBox.Text = _services.Settings.WorkingDirectory;
        _suppressEvents = false;
        BuildToolRows();
        LoadAudit();
    }

    private void BuildToolRows()
    {
        _toolSwitches.Clear();
        ToolRows.Children.Clear();
        foreach (ITool tool in _services.Tools.AllTools)
        {
            ToolDefinition def = tool.Definition;
            ToggleSwitch toggle = new()
            {
                IsOn = _services.Settings.AllowedToolNames.Contains(def.Name, StringComparer.OrdinalIgnoreCase),
                OffContent = string.Empty,
                OnContent = string.Empty,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            toggle.Toggled += (_, _) => OnToolToggleChanged(def.Name, toggle.IsOn);

            Grid row = new() { ColumnSpacing = 12, Padding = new Thickness(12, 8, 12, 8) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Background = _services.Palette.SurfaceAltBrush;
            row.CornerRadius = new CornerRadius(6);

            StackPanel info = new() { Spacing = 3 };
            info.Children.Add(new TextBlock
            {
                Text = def.Name,
                FontSize = 13,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                Foreground = _services.Palette.TextPrimaryBrush
            });
            info.Children.Add(new TextBlock
            {
                Text = def.Description,
                FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap,
                Foreground = _services.Palette.TextSecondaryBrush
            });

            TextBlock riskText = new()
            {
                Text = def.AlwaysConfirm ? "始终确认" : "只读",
                FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = def.AlwaysConfirm ? _services.Palette.DangerBrush : _services.Palette.SuccessBrush
            };
            row.Children.Add(riskText);
            row.Children.Add(info);
            row.Children.Add(toggle);
            Grid.SetColumn(riskText, 0);
            Grid.SetColumn(info, 1);
            Grid.SetColumn(toggle, 2);
            ToolRows.Children.Add(row);
            _toolSwitches[def.Name] = toggle;
        }
    }

    private void OnToolToggleChanged(string name, bool enabled)
    {
        if (_suppressEvents) return;
        List<string> allowed = _services.Settings.AllowedToolNames.ToList();
        if (enabled && !allowed.Contains(name, StringComparer.OrdinalIgnoreCase))
        {
            allowed.Add(name);
        }
        else if (!enabled)
        {
            allowed.RemoveAll(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
        }
        _services.Settings.AllowedToolNames = allowed;
        _services.SaveSettings();
    }

    private void SettingChanged(object sender, RoutedEventArgs e)
    {
        if (_suppressEvents) return;
        _services.Settings.ToolsEnabled = ToolsEnabledSwitch.IsOn;
        _services.Settings.RequireToolConfirmation = ConfirmToolSwitch.IsOn;
        if (int.TryParse(MaxRoundsBox.Text, out int rounds))
        {
            _services.Settings.MaxToolRounds = Math.Clamp(rounds, 1, 8);
        }
        if (int.TryParse(MaxOutputBox.Text, out int maxChars))
        {
            _services.Settings.MaxToolOutputChars = Math.Clamp(maxChars, 512, 200000);
        }
        string dir = WorkingDirBox.Text.Trim();
        if (!string.IsNullOrEmpty(dir))
        {
            _services.Settings.WorkingDirectory = dir;
        }
        _services.SaveSettings();
    }

    private async void PickFolderButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            FolderPicker picker = new() { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(MainWindow.Instance!));
            StorageFolder? folder = await picker.PickSingleFolderAsync();
            if (folder is not null)
            {
                WorkingDirBox.Text = folder.Path;
                SettingChanged(sender, e);
                ShowToolsInfo(InfoBarSeverity.Success, "工作目录已更新", folder.Path);
            }
        }
        catch (Exception ex)
        {
            ShowToolsInfo(InfoBarSeverity.Error, "无法选择目录", ex.Message);
        }
    }

    private void ClearAuditButton_Click(object sender, RoutedEventArgs e)
    {
        _services.ToolAudits.Clear();
        _services.SaveToolAudits();
        LoadAudit();
    }

    private void LoadAudit()
    {
        AuditList.ItemsSource = _services.ToolAudits
            .Take(60)
            .Select(a => new AuditListItem
            {
                Header = $"{a.Timestamp:MM-dd HH:mm:ss}  |  {a.ToolName}  |  {(a.Approved ? "已批准" : "已拒绝")}",
                ResultSummary = a.ResultSummary
            })
            .ToList();
    }

    private void ShowToolsInfo(InfoBarSeverity severity, string title, string message)
    {
        ToolsInfoBar.Severity = severity;
        ToolsInfoBar.Title = title;
        ToolsInfoBar.Message = message;
        ToolsInfoBar.IsOpen = true;
    }

    private sealed class AuditListItem
    {
        public string Header { get; set; } = string.Empty;
        public string ResultSummary { get; set; } = string.Empty;
    }
}
