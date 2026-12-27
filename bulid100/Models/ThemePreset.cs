namespace StarlightCode.Models;

public enum ThemeMode
{
    Light,
    Dark
}

public sealed class ThemePreset
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "新主题";
    public ThemeMode Mode { get; set; } = ThemeMode.Dark;
    public string Background { get; set; } = "#FF141821";
    public string Surface { get; set; } = "#FF1D2330";
    public string SurfaceAlt { get; set; } = "#FF262E3E";
    public string TextPrimary { get; set; } = "#FFEDF2FB";
    public string TextSecondary { get; set; } = "#FF9AA8BF";
    public string Accent { get; set; } = "#FF5B8DEF";
    public string Border { get; set; } = "#FF313B4E";
    public string UserBubble { get; set; } = "#FF2B4B7A";
    public string AssistantBubble { get; set; } = "#FF222A3A";
    public string Danger { get; set; } = "#FFE56B6F";
    public string Success { get; set; } = "#FF6BCB9B";
    public bool IsBuiltIn { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.Now;

    public ThemePreset Clone()
    {
        return new ThemePreset
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = Name + " 副本",
            Mode = Mode,
            Background = Background,
            Surface = Surface,
            SurfaceAlt = SurfaceAlt,
            TextPrimary = TextPrimary,
            TextSecondary = TextSecondary,
            Accent = Accent,
            Border = Border,
            UserBubble = UserBubble,
            AssistantBubble = AssistantBubble,
            Danger = Danger,
            Success = Success,
            IsBuiltIn = false,
            UpdatedAt = DateTime.Now
        };
    }
}
