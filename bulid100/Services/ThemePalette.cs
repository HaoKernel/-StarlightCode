using System.ComponentModel;
using System.Runtime.CompilerServices;
using Microsoft.UI;
using Windows.UI;
using Microsoft.UI.Xaml.Media;

namespace StarlightCode.Services;

public sealed class ThemePalette : INotifyPropertyChanged
{
    private SolidColorBrush _background = new(StarlightColorHelper.FromHex("#FF11151D"));
    private SolidColorBrush _surface = new(StarlightColorHelper.FromHex("#FF1A202C"));
    private SolidColorBrush _surfaceAlt = new(StarlightColorHelper.FromHex("#FF232B3A"));
    private SolidColorBrush _textPrimary = new(StarlightColorHelper.FromHex("#FFEDF2FA"));
    private SolidColorBrush _textSecondary = new(StarlightColorHelper.FromHex("#FF98A6BC"));
    private SolidColorBrush _accent = new(StarlightColorHelper.FromHex("#FF5B8DEF"));
    private SolidColorBrush _border = new(StarlightColorHelper.FromHex("#FF2E384B"));
    private SolidColorBrush _userBubble = new(StarlightColorHelper.FromHex("#FF294A7A"));
    private SolidColorBrush _assistantBubble = new(StarlightColorHelper.FromHex("#FF202838"));
    private SolidColorBrush _danger = new(StarlightColorHelper.FromHex("#FFE57373"));
    private SolidColorBrush _success = new(StarlightColorHelper.FromHex("#FF6BCB9B"));

    public SolidColorBrush BackgroundBrush => _background;
    public SolidColorBrush SurfaceBrush => _surface;
    public SolidColorBrush SurfaceAltBrush => _surfaceAlt;
    public SolidColorBrush TextPrimaryBrush => _textPrimary;
    public SolidColorBrush TextSecondaryBrush => _textSecondary;
    public SolidColorBrush AccentBrush => _accent;
    public SolidColorBrush BorderBrush => _border;
    public SolidColorBrush UserBubbleBrush => _userBubble;
    public SolidColorBrush AssistantBubbleBrush => _assistantBubble;
    public SolidColorBrush DangerBrush => _danger;
    public SolidColorBrush SuccessBrush => _success;

    public void Apply(Models.ThemePreset preset)
    {
        Set(_background, preset.Background);
        Set(_surface, preset.Surface);
        Set(_surfaceAlt, preset.SurfaceAlt);
        Set(_textPrimary, preset.TextPrimary);
        Set(_textSecondary, preset.TextSecondary);
        Set(_accent, preset.Accent);
        Set(_border, preset.Border);
        Set(_userBubble, preset.UserBubble);
        Set(_assistantBubble, preset.AssistantBubble);
        Set(_danger, preset.Danger);
        Set(_success, preset.Success);
    }

    private static void Set(SolidColorBrush brush, string hex)
    {
        brush.Color = StarlightColorHelper.FromHex(hex);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}

internal static class StarlightColorHelper
{
    public static Color FromHex(string hex)
    {
        if (string.IsNullOrWhiteSpace(hex))
        {
            return Colors.Black;
        }
        string value = hex.Trim().TrimStart('#');
        if (value.Length == 6)
        {
            value = "FF" + value;
        }
        if (value.Length != 8 || !uint.TryParse(value, System.Globalization.NumberStyles.HexNumber, null, out uint argb))
        {
            return Colors.Black;
        }

        return Color.FromArgb(
            (byte)(argb >> 24),
            (byte)(argb >> 16 & 0xFF),
            (byte)(argb >> 8 & 0xFF),
            (byte)(argb & 0xFF));
    }

    public static string Normalize(string hex)
    {
        string value = hex.Trim().TrimStart('#').ToUpperInvariant();
        if (value.Length == 6)
        {
            value = "FF" + value;
        }
        return value.Length == 8 ? "#" + value : "#FF5B8DEF";
    }
}
