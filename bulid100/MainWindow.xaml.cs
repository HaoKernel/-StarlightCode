using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using StarlightCode.Models;
using StarlightCode.Services;
using StarlightCode.Views;
using WinRT.Interop;

namespace StarlightCode;

public sealed partial class MainWindow : Window
{
    private readonly AppServices _services;

    public static MainWindow? Instance { get; private set; }

    public MainWindow(AppServices services)
    {
        InitializeComponent();
        _services = services;
        Instance = this;
        ConfigureWindowSize();
        _services.Themes.ThemeChanged += OnThemeChanged;
        OnThemeChanged(_services.Themes.ActiveTheme);
        UpdateHeader();
        NavView.SelectedItem = NavView.MenuItems[0];
        NavigateTo("Chat");
    }

    public AppServices Services => _services;

    public void NavigateTo(string tag)
    {
        Type pageType = tag switch
        {
            "Settings" => typeof(SettingsPage),
            "Prompts" => typeof(PromptsPage),
            "Themes" => typeof(ThemesPage),
            "Tools" => typeof(ToolsPage),
            _ => typeof(ChatPage)
        };

        if (ContentFrame.CurrentSourcePageType != pageType)
        {
            ContentFrame.Navigate(pageType, _services);
        }
        UpdateHeader();
    }

    public void SetStatus(string text)
    {
        DispatcherQueue.TryEnqueue(() => StatusText.Text = text);
    }

    public void ShowBanner(string message, InfoBarSeverity severity = InfoBarSeverity.Error)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            GlobalInfoBar.Severity = severity;
            GlobalInfoBar.Title = severity switch
            {
                InfoBarSeverity.Error => "连接或执行失败",
                InfoBarSeverity.Warning => "请注意",
                InfoBarSeverity.Success => "操作成功",
                _ => "提示"
            };
            GlobalInfoBar.Message = message;
            GlobalInfoBar.IsOpen = true;
        });
    }

    public void ClearBanner()
    {
        DispatcherQueue.TryEnqueue(() => GlobalInfoBar.IsOpen = false);
    }

    public void UpdateHeader()
    {
        ApiProfile profile = _services.ActiveProfile;
        HeaderInfoText.Text = $"{profile.Name}  |  {profile.NormalizedBaseUrl}";
        ConnectionText.Text = string.IsNullOrEmpty(profile.DefaultModel)
            ? "尚未选择模型"
            : $"当前模型：{profile.DefaultModel}";
    }

    private void OnThemeChanged(ThemePreset theme)
    {
        RootGrid.RequestedTheme = theme.Mode == ThemeMode.Dark ? ElementTheme.Dark : ElementTheme.Light;
    }

    private void NavView_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is NavigationViewItem item && item.Tag is string tag)
        {
            NavigateTo(tag);
        }
    }

    private void GlobalInfoBar_CloseButtonClick(InfoBar sender, object args)
    {
        sender.IsOpen = false;
    }

    private void ConfigureWindowSize()
    {
        IntPtr hwnd = WindowNative.GetWindowHandle(this);
        WindowId id = Win32Interop.GetWindowIdFromWindow(hwnd);
        AppWindow appWindow = AppWindow.GetFromWindowId(id);
        appWindow.Resize(new Windows.Graphics.SizeInt32(1280, 820));
        DisplayArea area = DisplayArea.GetFromWindowId(id, DisplayAreaFallback.Primary);
        int left = Math.Max(0, (area.WorkArea.Width - 1280) / 2);
        int top = Math.Max(0, (area.WorkArea.Height - 820) / 2);
        appWindow.Move(new Windows.Graphics.PointInt32(area.WorkArea.X + left, area.WorkArea.Y + top));
    }
}
