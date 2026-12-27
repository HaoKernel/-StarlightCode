using StarlightCode.Models;

namespace StarlightCode.Services.Tools;

public sealed class ToolRegistry
{
    private readonly Dictionary<string, ITool> _tools = new(StringComparer.OrdinalIgnoreCase);

    public ToolRegistry()
    {
        Register(new CurrentTimeTool());
        Register(new ListDirectoryTool());
        Register(new ReadTextFileTool());
        Register(new WriteTextFileTool());
    }

    public IReadOnlyCollection<ITool> AllTools => _tools.Values;

    public void Register(ITool tool)
    {
        _tools[tool.Definition.Name] = tool;
    }

    public bool TryGet(string name, out ITool? tool)
    {
        return _tools.TryGetValue(name, out tool);
    }

    public IReadOnlyList<ToolDefinition> GetDefinitions(AppSettings settings)
    {
        if (!settings.ToolsEnabled)
        {
            return Array.Empty<ToolDefinition>();
        }

        return _tools.Values
            .Where(t => settings.AllowedToolNames.Contains(t.Definition.Name, StringComparer.OrdinalIgnoreCase))
            .Select(t => t.Definition)
            .ToList();
    }

    public async Task<string> ExecuteAsync(
        string name,
        string argumentsJson,
        AppSettings settings,
        CancellationToken cancellationToken = default)
    {
        if (!_tools.TryGetValue(name, out ITool? tool) || tool is null)
        {
            return $"错误：未注册的工具 {name}。";
        }

        try
        {
            return await tool.ExecuteAsync(
                argumentsJson,
                settings.WorkingDirectory,
                settings.MaxToolOutputChars,
                cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return $"工具执行失败：{ex.Message}";
        }
    }
}
