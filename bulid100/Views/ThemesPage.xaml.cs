using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using StarlightCode.Models;
using StarlightCode.Services;

namespace StarlightCode.Views;

public sealed partial class ThemesPage : Page
{
    private readonly AppServices _services = App.Services;
    private readonly Dictionary<string, TextBox> _colorBoxes = new();
    private readonly Dictionary<string, Border> _colorSwatches = new();
    private bool _suppressEvents;

    private static readonly (string Label, string Property)[] ColorFields =
    {
        ("页面背景", nameof(ThemePreset.Background)),
        ("卡片背景", nameof(ThemePreset.Surface)),
        ("次级背景", nameof(ThemePreset.SurfaceAlt)),
        ("主文字", nameof(ThemePreset.TextPrimary)),
        ("次文字", nameof(ThemePreset.TextSecondary)),
        ("强调色", nameof(ThemePreset.Accent)),
        ("边框色", nameof(ThemePreset.Border)),
        ("用户气泡", nameof(ThemePreset.UserBubble)),
        ("助手气泡", nameof(ThemePreset.AssistantBubble)),
        ("警示色", nameof(ThemePreset.Danger)),
        ("成功色", nameof(ThemePreset.Success))
    };

    public ThemesPage()
    {
        InitializeComponent();
        ThemeModeCombo.ItemsSource = new List<string> { "深色", "浅色" };
        BuildColorEditor();
        Loaded += ThemesPage_Loaded;
    }

    private void BuildColorEditor()
    {
        foreach ((string label, string property) in ColorFields)
        {
            TextBox box = new()
            {
                PlaceholderText = "#FF5B8DEF",
                FontFamily = new FontFamily("Consolas"),
                FontSize = 12,
                Background = _services.Palette.SurfaceAltBrush,
                Foreground = _services.Palette.TextPrimaryBrush,
                BorderBrush = _services.Palette.BorderBrush
            };
            Border swatch = new()
            {
                Width = 28,
                Height = 22,
                CornerRadius = new CornerRadius(4),
                BorderBrush = _services.Palette.BorderBrush,
                BorderThickness = new Thickness(1)
            };
            box.TextChanged += (_, _) =>
            {
                swatch.Background = new SolidColorBrush(StarlightColorHelper.FromHex(box.Text));
            };

            Grid row = new() { ColumnSpacing = 10 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
            TextBlock labelText = new()
            {
                Text = label,
                FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = _services.Palette.TextSecondaryBrush
            };
            row.Children.Add(labelText);
            row.Children.Add(box);
            row.Children.Add(swatch);
            Grid.SetColumn(labelText, 0);
            Grid.SetColumn(box, 1);
            Grid.SetColumn(swatch, 2);
            ColorRows.Children.Add(row);
            _colorBoxes[property] = box;
            _colorSwatches[property] = swatch;
        }
    }

    private void ThemesPage_Loaded(object sender, RoutedEventArgs e)
    {
        LoadList();
    }

    private ThemePreset? SelectedTheme =>
        ThemeList.SelectedItem is ThemeListItem item
            ? _services.Themes.Themes.FirstOrDefault(t => t.Id == item.ThemeId)
            : null;

    private void LoadList(string? selectId = null)
    {
        _suppressEvents = true;
        List<ThemeListItem> items = _services.Themes.Themes.Select(t => new ThemeListItem
        {
            ThemeId = t.Id,
            Name = t.Name,
            ModeText = t.IsBuiltIn ? $"内置 · {(t.Mode == ThemeMode.Dark ? "深色" : "浅色")}" : (t.Mode == ThemeMode.Dark ? "自定义 · 深色" : "自定义 · 浅色"),
            AppliedText = t.Id == _services.Settings.ActiveThemeId ? "当前使用中" : string.Empty,
            CardBackground = Brush(t.Surface),
            CardBorder = Brush(t.Border),
            CardText = Brush(t.TextPrimary),
            CardMuted = Brush(t.TextSecondary),
            SwatchBackground = Brush(t.Background),
            SwatchSurface = Brush(t.SurfaceAlt),
            SwatchAccent = Brush(t.Accent),
            SwatchUser = Brush(t.UserBubble)
        }).ToList();
        ThemeList.ItemsSource = items;

        string target = selectId ?? _services.Settings.ActiveThemeId;
        ThemeList.SelectedItem = items.FirstOrDefault(i => i.ThemeId == target) ?? items.FirstOrDefault();
        _suppressEvents = false;
        FillEditor(SelectedTheme);
    }

    private static SolidColorBrush Brush(string hex) => new(StarlightColorHelper.FromHex(hex));

    private void FillEditor(ThemePreset? theme)
    {
        if (theme is null) return;
        ThemeNameBox.Text = theme.Name;
        ThemeModeCombo.SelectedIndex = theme.Mode == ThemeMode.Dark ? 0 : 1;
        foreach ((_, string property) in ColorFields)
        {
            string value = (string)typeof(ThemePreset).GetProperty(property)!.GetValue(theme)!;
            _colorBoxes[property].Text = value;
            _colorSwatches[property].Background = Brush(value);
        }
        DeleteThemeButton.IsEnabled = !theme.IsBuiltIn;
        UpdateThemeButton.IsEnabled = !theme.IsBuiltIn;
    }

    private ThemePreset BuildFromEditor()
    {
        ThemePreset preset = new()
        {
            Name = string.IsNullOrWhiteSpace(ThemeNameBox.Text) ? "自定义主题" : ThemeNameBox.Text.Trim(),
            Mode = ThemeModeCombo.SelectedIndex == 1 ? ThemeMode.Light : ThemeMode.Dark
        };
        foreach ((_, string property) in ColorFields)
        {
            typeof(ThemePreset).GetProperty(property)!.SetValue(
                preset,
                StarlightColorHelper.Normalize(_colorBoxes[property].Text));
        }
        return preset;
    }

    private void ThemeList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressEvents) return;
        FillEditor(SelectedTheme);
    }

    private void ApplyThemeButton_Click(object sender, RoutedEventArgs e)
    {
        ThemePreset? theme = SelectedTheme;
        if (theme is null) return;
        _services.Themes.Apply(theme.Id);
        _services.SaveSettings();
        LoadList(theme.Id);
        ShowThemeInfo(InfoBarSeverity.Success, "主题已应用", $"当前主题：{theme.Name}");
    }

    private void SaveAsNewButton_Click(object sender, RoutedEventArgs e)
    {
        ThemePreset created = BuildFromEditor();
        _services.Themes.Add(created);
        _services.Themes.Apply(created.Id);
        _services.SaveSettings();
        LoadList(created.Id);
        ShowThemeInfo(InfoBarSeverity.Success, "已新增并应用主题", $"主题「{created.Name}」已保存。");
    }

    private void UpdateThemeButton_Click(object sender, RoutedEventArgs e)
    {
        ThemePreset? theme = SelectedTheme;
        if (theme is null || theme.IsBuiltIn) return;
        ThemePreset edited = BuildFromEditor();
        edited.Id = theme.Id;
        _services.Themes.Update(edited);
        LoadList(edited.Id);
        ShowThemeInfo(InfoBarSeverity.Success, "已保存修改", $"主题「{edited.Name}」已更新。");
    }

    private void DeleteThemeButton_Click(object sender, RoutedEventArgs e)
    {
        ThemePreset? theme = SelectedTheme;
        if (theme is null || theme.IsBuiltIn) return;
        _services.Themes.Remove(theme.Id);
        _services.SaveSettings();
        LoadList();
        ShowThemeInfo(InfoBarSeverity.Success, "已删除主题", $"主题「{theme.Name}」已删除。");
    }

    private void ShowThemeInfo(InfoBarSeverity severity, string title, string message)
    {
        ThemeInfoBar.Severity = severity;
        ThemeInfoBar.Title = title;
        ThemeInfoBar.Message = message;
        ThemeInfoBar.IsOpen = true;
    }

    private sealed class ThemeListItem
    {
        public string ThemeId { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string ModeText { get; set; } = string.Empty;
        public string AppliedText { get; set; } = string.Empty;
        public SolidColorBrush CardBackground { get; set; } = new(Colors.Black);
        public SolidColorBrush CardBorder { get; set; } = new(Colors.Black);
        public SolidColorBrush CardText { get; set; } = new(Colors.White);
        public SolidColorBrush CardMuted { get; set; } = new(Colors.Gray);
        public SolidColorBrush SwatchBackground { get; set; } = new(Colors.Black);
        public SolidColorBrush SwatchSurface { get; set; } = new(Colors.Black);
        public SolidColorBrush SwatchAccent { get; set; } = new(Colors.Black);
        public SolidColorBrush SwatchUser { get; set; } = new(Colors.Black);
    }
}
