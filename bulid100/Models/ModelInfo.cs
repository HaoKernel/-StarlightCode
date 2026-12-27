namespace StarlightCode.Models;

public sealed class ModelInfo
{
    public string Id { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string? OwnedBy { get; set; }
    public string Label => string.IsNullOrWhiteSpace(DisplayName) || DisplayName == Id
        ? Id
        : $"{DisplayName} ({Id})";

    public override string ToString() => Label;
}
