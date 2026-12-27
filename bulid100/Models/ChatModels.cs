namespace StarlightCode.Models;

public enum MessageRole
{
    System,
    User,
    Assistant,
    Tool
}

public sealed class ToolCallRequest
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string ArgumentsJson { get; set; } = "{}";
}

public sealed class ChatMessage
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public MessageRole Role { get; set; }
    public string Content { get; set; } = string.Empty;
    public DateTime Timestamp { get; set; } = DateTime.Now;
    public string? ToolCallId { get; set; }
    public string? ToolName { get; set; }
    public List<ToolCallRequest> ToolCalls { get; set; } = new();
    public bool IsStreaming { get; set; }
}

public sealed class ChatStreamChunk
{
    public string? TextDelta { get; set; }
    public List<ToolCallRequest>? ToolCalls { get; set; }
    public int? InputTokens { get; set; }
    public int? OutputTokens { get; set; }
}

public sealed class Conversation
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = "新对话";
    public string ProfileId { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
    public string SystemPrompt { get; set; } = string.Empty;
    public string AppliedPromptId { get; set; } = string.Empty;
    public List<ChatMessage> Messages { get; set; } = new();
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
}
