using System.Text;
using StarlightCode.Models;
using StarlightCode.Services.Tools;

namespace StarlightCode.Services;

public sealed class ChatOrchestrator
{
    private readonly ProtocolRegistry _protocols;
    private readonly ToolRegistry _tools;
    private readonly LocalStore _store;
    private readonly AppSettings _settings;

    public Func<ToolCallRequest, ITool, Task<bool>>? ConfirmToolAsync { get; set; }
    public Action<ToolAuditEntry>? OnToolAudit { get; set; }
    public Action<string>? OnStatus { get; set; }

    public ChatOrchestrator(ProtocolRegistry protocols, ToolRegistry tools, LocalStore store, AppSettings settings)
    {
        _protocols = protocols;
        _tools = tools;
        _store = store;
        _settings = settings;
    }

    public async Task RunAsync(
        Conversation conversation,
        ApiProfile profile,
        string userInput,
        Action<ChatStreamChunk> onChunk,
        CancellationToken cancellationToken = default)
    {
        ChatMessage userMessage = new() { Role = MessageRole.User, Content = userInput };
        conversation.Messages.Add(userMessage);
        if (conversation.Title == "新对话")
        {
            conversation.Title = userInput.Length > 28 ? userInput[..28] + "..." : userInput;
        }

        List<ChatMessage> working = new();
        if (!string.IsNullOrWhiteSpace(conversation.SystemPrompt))
        {
            working.Add(new ChatMessage { Role = MessageRole.System, Content = conversation.SystemPrompt });
        }
        working.AddRange(conversation.Messages);

        IReadOnlyList<ToolDefinition> definitions = profile.EnableTools
            ? _tools.GetDefinitions(_settings)
            : Array.Empty<ToolDefinition>();
        IAIProtocolAdapter adapter = _protocols.Get(profile.Protocol);
        int maxRounds = Math.Clamp(_settings.MaxToolRounds, 1, 8);

        for (int round = 0; round < maxRounds; round++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            OnStatus?.Invoke(round == 0 ? "正在连接模型..." : $"正在执行第 {round + 1} 轮工具调用...");

            StringBuilder assistantText = new();
            List<ToolCallRequest> collectedCalls = new();
            Dictionary<string, ToolAccumulator> streamCalls = new();

            await foreach (ChatStreamChunk chunk in adapter.StreamChatAsync(
                profile, conversation.Model, working, definitions, cancellationToken).ConfigureAwait(false))
            {
                if (!string.IsNullOrEmpty(chunk.TextDelta))
                {
                    assistantText.Append(chunk.TextDelta);
                    onChunk(new ChatStreamChunk { TextDelta = chunk.TextDelta });
                }

                if (chunk.ToolCalls is { Count: > 0 })
                {
                    foreach (ToolCallRequest call in chunk.ToolCalls)
                    {
                        string key = string.IsNullOrEmpty(call.Id) ? "idx_" + streamCalls.Count : call.Id;
                        if (!streamCalls.TryGetValue(key, out ToolAccumulator? acc))
                        {
                            acc = new ToolAccumulator();
                            streamCalls[key] = acc;
                        }
                        if (!string.IsNullOrEmpty(call.Id)) acc.Id = call.Id;
                        if (!string.IsNullOrEmpty(call.Name)) acc.Name = call.Name;
                        if (!string.IsNullOrEmpty(call.ArgumentsJson)) acc.Arguments.Append(call.ArgumentsJson);
                    }
                }
            }

            if (streamCalls.Count > 0 && collectedCalls.Count == 0)
            {
                collectedCalls = streamCalls.Values.Select(a => a.ToRequest()).ToList();
            }

            ChatMessage assistantMessage = new()
            {
                Role = MessageRole.Assistant,
                Content = assistantText.ToString(),
                ToolCalls = collectedCalls
            };
            conversation.Messages.Add(assistantMessage);
            working.Add(assistantMessage);
            conversation.UpdatedAt = DateTime.Now;
            _store.Save("conversations.json", conversation);

            if (collectedCalls.Count == 0 || !_settings.ToolsEnabled || definitions.Count == 0)
            {
                OnStatus?.Invoke("就绪");
                return;
            }

            foreach (ToolCallRequest call in collectedCalls)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!_tools.TryGet(call.Name, out ITool? tool) || tool is null)
                {
                    ChatMessage denied = new()
                    {
                        Role = MessageRole.Tool,
                        ToolCallId = call.Id,
                        ToolName = call.Name,
                        Content = $"错误：工具 {call.Name} 未在白名单中或未注册。"
                    };
                    conversation.Messages.Add(denied);
                    working.Add(denied);
                    continue;
                }

                bool approved = true;
                if (_settings.RequireToolConfirmation || tool.Definition.AlwaysConfirm)
                {
                    OnStatus?.Invoke($"等待确认：{tool.Definition.Name}");
                    approved = ConfirmToolAsync is null || await ConfirmToolAsync(call, tool).ConfigureAwait(false);
                }

                string result;
                if (!approved)
                {
                    result = "用户拒绝了此工具调用。";
                }
                else
                {
                    OnStatus?.Invoke($"正在执行工具：{tool.Definition.Name}");
                    result = await _tools.ExecuteAsync(call.Name, call.ArgumentsJson, _settings, cancellationToken).ConfigureAwait(false);
                }

                ChatMessage toolMessage = new()
                {
                    Role = MessageRole.Tool,
                    ToolCallId = call.Id,
                    ToolName = call.Name,
                    Content = result
                };
                conversation.Messages.Add(toolMessage);
                working.Add(toolMessage);

                OnToolAudit?.Invoke(new ToolAuditEntry
                {
                    ToolName = call.Name,
                    ArgumentsJson = call.ArgumentsJson,
                    ResultSummary = result.Length > 300 ? result[..300] + "..." : result,
                    Approved = approved
                });
            }

            OnStatus?.Invoke("工具执行完成，正在整理回复...");
            _store.Save("conversations.json", conversation);
        }

        OnStatus?.Invoke("已达到最大工具调用轮数，请继续提问。");
    }

    private sealed class ToolAccumulator
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public StringBuilder Arguments { get; } = new();

        public ToolCallRequest ToRequest()
        {
            string text = Arguments.ToString().Trim();
            return new ToolCallRequest
            {
                Id = string.IsNullOrEmpty(Id) ? "call_" + Guid.NewGuid().ToString("N")[..8] : Id,
                Name = Name,
                ArgumentsJson = string.IsNullOrEmpty(text) ? "{}" : text
            };
        }
    }
}
