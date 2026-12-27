using StarlightCode.Models;

namespace StarlightCode.Services.Tools;

public interface ITool
{
    ToolDefinition Definition { get; }

    Task<string> ExecuteAsync(string argumentsJson, string workingDirectory, int maxOutputChars, CancellationToken cancellationToken = default);
}
