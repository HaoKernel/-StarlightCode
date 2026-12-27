namespace StarlightCode.Models;

public sealed class ToolDefinition
{
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string ParametersJson { get; set; } = "{\"type\":\"object\",\"properties\":{}}";
    public bool AlwaysConfirm { get; set; } = true;
}

public sealed class ToolAuditEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string ToolName { get; set; } = string.Empty;
    public string ArgumentsJson { get; set; } = string.Empty;
    public string ResultSummary { get; set; } = string.Empty;
    public bool Approved { get; set; }
    public DateTime Timestamp { get; set; } = DateTime.Now;
}

public sealed class AppSettings
{
    public string ActiveProfileId { get; set; } = string.Empty;
    public string ActiveThemeId { get; set; } = string.Empty;
    public bool ToolsEnabled { get; set; } = true;
    public bool RequireToolConfirmation { get; set; } = true;
    public List<string> AllowedToolNames { get; set; } = new();
    public string WorkingDirectory { get; set; } = string.Empty;
    public int MaxToolOutputChars { get; set; } = 16000;
    public int MaxToolRounds { get; set; } = 3;
}
