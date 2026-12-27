using System.Text;
using System.Text.Json;
using StarlightCode.Models;

namespace StarlightCode.Services.Tools;

public sealed class CurrentTimeTool : ITool
{
    public ToolDefinition Definition => new()
    {
        Name = "get_current_time",
        Description = "获取本机当前日期与时间（ISO 8601 格式，含本地时区偏移）。",
        ParametersJson = "{\"type\":\"object\",\"properties\":{},\"additionalProperties\":false}",
        AlwaysConfirm = false
    };

    public Task<string> ExecuteAsync(string argumentsJson, string workingDirectory, int maxOutputChars, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(DateTimeOffset.Now.ToString("yyyy-MM-ddTHH:mm:sszzz"));
    }
}

public sealed class ListDirectoryTool : ITool
{
    public ToolDefinition Definition => new()
    {
        Name = "list_directory",
        Description = "列出工作目录内指定子目录的文件与文件夹，仅允许读取工作目录范围内的内容。",
        ParametersJson = "{\"type\":\"object\",\"properties\":{\"path\":{\"type\":\"string\",\"description\":\"相对工作目录的路径，'.' 表示根目录\"},\"maxEntries\":{\"type\":\"integer\",\"description\":\"最多返回条目数，默认 50\"}},\"additionalProperties\":false}",
        AlwaysConfirm = false
    };

    public Task<string> ExecuteAsync(string argumentsJson, string workingDirectory, int maxOutputChars, CancellationToken cancellationToken = default)
    {
        JsonElement args = ToolArgumentParser.ParseArgs(argumentsJson);
        string relative = ToolArgumentParser.GetString(args, "path") ?? ".";
        int maxEntries = Math.Clamp(ToolArgumentParser.GetInt(args, "maxEntries", 50), 1, 200);
        string target = ToolPathGuard.Resolve(workingDirectory, relative);
        if (!Directory.Exists(target))
        {
            return Task.FromResult($"目录不存在：{relative}");
        }

        StringBuilder sb = new();
        int count = 0;
        foreach (string dir in Directory.EnumerateDirectories(target).OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
        {
            sb.AppendLine("[DIR] " + Path.GetFileName(dir));
            if (++count >= maxEntries) break;
        }
        foreach (string file in Directory.EnumerateFiles(target).OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
        {
            FileInfo info = new(file);
            sb.AppendLine($"[FILE] {info.Name} ({info.Length} bytes)");
            if (++count >= maxEntries) break;
        }

        return Task.FromResult(ToolArgumentParser.Truncate(sb.ToString().Trim(), maxOutputChars));
    }
}

public sealed class ReadTextFileTool : ITool
{
    public ToolDefinition Definition => new()
    {
        Name = "read_text_file",
        Description = "读取工作目录内的 UTF-8 文本文件，禁止读取密钥、凭据及隐藏配置文件。",
        ParametersJson = "{\"type\":\"object\",\"properties\":{\"path\":{\"type\":\"string\",\"description\":\"相对工作目录的文件路径\"},\"maxChars\":{\"type\":\"integer\",\"description\":\"最多返回字符数，默认 12000\"}},\"required\":[\"path\"],\"additionalProperties\":false}",
        AlwaysConfirm = false
    };

    public Task<string> ExecuteAsync(string argumentsJson, string workingDirectory, int maxOutputChars, CancellationToken cancellationToken = default)
    {
        JsonElement args = ToolArgumentParser.ParseArgs(argumentsJson);
        string relative = ToolArgumentParser.GetString(args, "path") ?? string.Empty;
        if (string.IsNullOrWhiteSpace(relative))
        {
            return Task.FromResult("缺少参数 path。");
        }

        string target = ToolPathGuard.Resolve(workingDirectory, relative);
        if (!ToolPathGuard.IsAllowedFile(target))
        {
            return Task.FromResult("出于安全策略，禁止读取该文件（密钥、凭据或隐藏配置）。");
        }
        if (!File.Exists(target))
        {
            return Task.FromResult($"文件不存在：{relative}");
        }

        FileInfo info = new(target);
        if (info.Length > 1024 * 1024)
        {
            return Task.FromResult("文件超过 1 MB 读取上限，请指定更小的文件。");
        }

        int maxChars = Math.Clamp(ToolArgumentParser.GetInt(args, "maxChars", 12000), 256, Math.Max(256, maxOutputChars));
        string content = File.ReadAllText(target, Encoding.UTF8);
        return Task.FromResult(ToolArgumentParser.Truncate(content, maxChars));
    }
}

public sealed class WriteTextFileTool : ITool
{
    public ToolDefinition Definition => new()
    {
        Name = "write_text_file",
        Description = "在工作目录内创建或覆盖 UTF-8 文本文件，执行前始终需要用户明确确认。",
        ParametersJson = "{\"type\":\"object\",\"properties\":{\"path\":{\"type\":\"string\",\"description\":\"相对工作目录的文件路径\"},\"content\":{\"type\":\"string\",\"description\":\"要写入的文本内容\"}},\"required\":[\"path\",\"content\"],\"additionalProperties\":false}",
        AlwaysConfirm = true
    };

    public Task<string> ExecuteAsync(string argumentsJson, string workingDirectory, int maxOutputChars, CancellationToken cancellationToken = default)
    {
        JsonElement args = ToolArgumentParser.ParseArgs(argumentsJson);
        string relative = ToolArgumentParser.GetString(args, "path") ?? string.Empty;
        string content = ToolArgumentParser.GetString(args, "content") ?? string.Empty;
        if (string.IsNullOrWhiteSpace(relative))
        {
            return Task.FromResult("缺少参数 path。");
        }

        string target = ToolPathGuard.Resolve(workingDirectory, relative);
        if (!ToolPathGuard.IsAllowedFile(target))
        {
            return Task.FromResult("出于安全策略，禁止写入该文件（密钥、凭据或隐藏配置）。");
        }

        string? dir = Path.GetDirectoryName(target);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }
        File.WriteAllText(target, content, new UTF8Encoding(false));
        return Task.FromResult($"已写入文件：{relative}（{content.Length} 字符）");
    }
}

internal static class ToolPathGuard
{
    public static string Resolve(string workingDirectory, string relativePath)
    {
        string root = Path.GetFullPath(workingDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string combined = Path.IsPathRooted(relativePath)
            ? Path.GetFullPath(relativePath)
            : Path.GetFullPath(Path.Combine(root, relativePath));
        string prefix = root + Path.DirectorySeparatorChar;
        if (!combined.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(combined, root, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("访问被拒绝：目标路径超出工作目录范围。");
        }
        return combined;
    }

    public static bool IsAllowedFile(string fullPath)
    {
        string name = Path.GetFileName(fullPath);
        if (string.IsNullOrEmpty(name) || name.StartsWith('.'))
        {
            return false;
        }

        string[] blocked =
        {
            ".env", "id_rsa", "id_ed25519", "credentials.json",
            "appsettings.json", "secrets.json", "config.json"
        };
        string lower = name.ToLowerInvariant();
        if (blocked.Any(b => lower == b) || lower.EndsWith(".key", StringComparison.Ordinal) ||
            lower.EndsWith(".pem", StringComparison.Ordinal) || lower.EndsWith(".pfx", StringComparison.Ordinal))
        {
            return false;
        }
        return true;
    }
}

internal static class ToolArgumentParser
{
    public static JsonElement ParseArgs(string json)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(json) ? "{}" : json);
            return doc.RootElement.ValueKind == JsonValueKind.Object ? doc.RootElement.Clone() : EmptyObject();
        }
        catch (JsonException)
        {
            return EmptyObject();
        }
    }

    public static string? GetString(JsonElement element, string property)
    {
        return element.ValueKind == JsonValueKind.Object &&
               element.TryGetProperty(property, out JsonElement v) &&
               v.ValueKind == JsonValueKind.String
            ? v.GetString()
            : null;
    }

    public static int GetInt(JsonElement element, string property, int fallback)
    {
        return element.ValueKind == JsonValueKind.Object &&
               element.TryGetProperty(property, out JsonElement v) &&
               v.ValueKind == JsonValueKind.Number &&
               v.TryGetInt32(out int value)
            ? value
            : fallback;
    }

    public static string Truncate(string text, int maxChars)
    {
        return text.Length <= maxChars ? text : text[..maxChars] + "\n...[内容已截断]";
    }

    private static JsonElement EmptyObject()
    {
        using JsonDocument doc = JsonDocument.Parse("{}");
        return doc.RootElement.Clone();
    }
}
