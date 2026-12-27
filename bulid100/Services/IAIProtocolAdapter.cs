using StarlightCode.Models;

namespace StarlightCode.Services;

public interface IAIProtocolAdapter
{
    ApiProtocol Protocol { get; }

    Task<IReadOnlyList<ModelInfo>> FetchModelsAsync(ApiProfile profile, CancellationToken cancellationToken = default);

    IAsyncEnumerable<ChatStreamChunk> StreamChatAsync(
        ApiProfile profile,
        string model,
        IReadOnlyList<ChatMessage> messages,
        IReadOnlyList<ToolDefinition> tools,
        CancellationToken cancellationToken = default);
}
