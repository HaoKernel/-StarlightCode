using StarlightCode.Models;

namespace StarlightCode.Services;

public sealed class ThemeService
{
    private const string FileName = "themes.json";
    private readonly LocalStore _store;
    private readonly ThemePalette _palette;
    private readonly AppSettings _settings;

    public List<ThemePreset> Themes { get; private set; } = new();
    public event Action<ThemePreset>? ThemeChanged;

    public ThemeService(LocalStore store, ThemePalette palette, AppSettings settings)
    {
        _store = store;
        _palette = palette;
        _settings = settings;
        Themes = _store.Load<List<ThemePreset>>(FileName, new List<ThemePreset>());
        if (Themes.Count == 0)
        {
            Themes = BuildBuiltInThemes();
            Save();
        }

        foreach (ThemePreset builtIn in BuildBuiltInThemes())
        {
            if (!Themes.Any(t => t.Id == builtIn.Id))
            {
                Themes.Add(builtIn);
            }
        }
    }

    public ThemePreset ActiveTheme =>
        Themes.FirstOrDefault(t => t.Id == _settings.ActiveThemeId) ?? Themes[0];

    public void Apply(string themeId)
    {
        ThemePreset theme = Themes.FirstOrDefault(t => t.Id == themeId) ?? Themes[0];
        _settings.ActiveThemeId = theme.Id;
        _palette.Apply(theme);
        ThemeChanged?.Invoke(theme);
    }

    public void ApplyCurrent()
    {
        _palette.Apply(ActiveTheme);
        ThemeChanged?.Invoke(ActiveTheme);
    }

    public ThemePreset Add(ThemePreset preset)
    {
        preset.Id = Guid.NewGuid().ToString("N");
        preset.IsBuiltIn = false;
        preset.UpdatedAt = DateTime.Now;
        Normalize(preset);
        Themes.Add(preset);
        Save();
        return preset;
    }

    public void Update(ThemePreset preset)
    {
        ThemePreset? existing = Themes.FirstOrDefault(t => t.Id == preset.Id);
        if (existing is null || existing.IsBuiltIn)
        {
            return;
        }
        Normalize(preset);
        preset.UpdatedAt = DateTime.Now;
        int index = Themes.IndexOf(existing);
        Themes[index] = preset;
        Save();
        if (_settings.ActiveThemeId == preset.Id)
        {
            Apply(preset.Id);
        }
    }

    public bool Remove(string id)
    {
        ThemePreset? existing = Themes.FirstOrDefault(t => t.Id == id);
        if (existing is null || existing.IsBuiltIn)
        {
            return false;
        }
        Themes.Remove(existing);
        Save();
        if (_settings.ActiveThemeId == id)
        {
            Apply(Themes[0].Id);
        }
        return true;
    }

    public void Save()
    {
        _store.Save(FileName, Themes);
    }

    private static void Normalize(ThemePreset preset)
    {
        preset.Background = StarlightColorHelper.Normalize(preset.Background);
        preset.Surface = StarlightColorHelper.Normalize(preset.Surface);
        preset.SurfaceAlt = StarlightColorHelper.Normalize(preset.SurfaceAlt);
        preset.TextPrimary = StarlightColorHelper.Normalize(preset.TextPrimary);
        preset.TextSecondary = StarlightColorHelper.Normalize(preset.TextSecondary);
        preset.Accent = StarlightColorHelper.Normalize(preset.Accent);
        preset.Border = StarlightColorHelper.Normalize(preset.Border);
        preset.UserBubble = StarlightColorHelper.Normalize(preset.UserBubble);
        preset.AssistantBubble = StarlightColorHelper.Normalize(preset.AssistantBubble);
        preset.Danger = StarlightColorHelper.Normalize(preset.Danger);
        preset.Success = StarlightColorHelper.Normalize(preset.Success);
    }

    private static List<ThemePreset> BuildBuiltInThemes()
    {
        return new List<ThemePreset>
        {
            new()
            {
                Id = "builtin-obsidian", Name = "曜石深空", Mode = ThemeMode.Dark, IsBuiltIn = true,
                Background = "#FF11151D", Surface = "#FF1A202C", SurfaceAlt = "#FF232B3A",
                TextPrimary = "#FFEDF2FA", TextSecondary = "#FF98A6BC", Accent = "#FF5B8DEF",
                Border = "#FF2E384B", UserBubble = "#FF294A7A", AssistantBubble = "#FF202838",
                Danger = "#FFE57373", Success = "#FF6BCB9B"
            },
            new()
            {
                Id = "builtin-daylight", Name = "云岫晨光", Mode = ThemeMode.Light, IsBuiltIn = true,
                Background = "#FFF3F6FA", Surface = "#FFFFFFFF", SurfaceAlt = "#FFE9EFF7",
                TextPrimary = "#FF1F2937", TextSecondary = "#FF5F6B7D", Accent = "#FF2F6FE4",
                Border = "#FFD5DFEC", UserBubble = "#FFDCE9FF", AssistantBubble = "#FFF4F7FC",
                Danger = "#FFD14343", Success = "#FF1E9E67"
            },
            new()
            {
                Id = "builtin-aurora", Name = "极光青蓝", Mode = ThemeMode.Dark, IsBuiltIn = true,
                Background = "#FF0D1B1E", Surface = "#FF14272B", SurfaceAlt = "#FF1B353A",
                TextPrimary = "#FFE6F7F5", TextSecondary = "#FF8FB5B2", Accent = "#FF2DD4BF",
                Border = "#FF27474A", UserBubble = "#FF155E5A", AssistantBubble = "#FF193237",
                Danger = "#FFF87171", Success = "#FF34D399"
            },
            new()
            {
                Id = "builtin-mist", Name = "雾蓝浅灰", Mode = ThemeMode.Light, IsBuiltIn = true,
                Background = "#FFEEF2F6", Surface = "#FFFAFBFD", SurfaceAlt = "#FFE3E9F0",
                TextPrimary = "#FF243447", TextSecondary = "#FF657588", Accent = "#FF6B5CE7",
                Border = "#FFD2DCE8", UserBubble = "#FFE3DFFF", AssistantBubble = "#FFF5F6FA",
                Danger = "#FFDC4C4C", Success = "#FF249A72"
            },
            new()
            {
                Id = "builtin-amber", Name = "琥珀暖夜", Mode = ThemeMode.Dark, IsBuiltIn = true,
                Background = "#FF1A1613", Surface = "#FF26201B", SurfaceAlt = "#FF322A23",
                TextPrimary = "#FFF7EFE6", TextSecondary = "#FFC0A994", Accent = "#FFF59E0B",
                Border = "#FF44382E", UserBubble = "#FF5C431D", AssistantBubble = "#FF2E2620",
                Danger = "#FFF87171", Success = "#FF6BCB9B"
            }
        };
    }
}
