using StarlightCode.Models;

namespace StarlightCode.Services;

public sealed class ProtocolRegistry
{
    private readonly Dictionary<ApiProtocol, IAIProtocolAdapter> _adapters = new();

    public ProtocolRegistry()
    {
        Register(new OpenAIProtocolAdapter());
        Register(new AnthropicProtocolAdapter());
    }

    public void Register(IAIProtocolAdapter adapter)
    {
        _adapters[adapter.Protocol] = adapter;
    }

    public IAIProtocolAdapter Get(ApiProtocol protocol)
    {
        return _adapters.TryGetValue(protocol, out IAIProtocolAdapter? adapter)
            ? adapter
            : throw new ConnectionException($"尚未注册协议适配器：{protocol}");
    }

    public IReadOnlyList<string> ProtocolNames => _adapters.Keys
        .OrderBy(k => k)
        .Select(k => k == ApiProtocol.OpenAICompatible ? "OpenAI 兼容" : "Anthropic")
        .ToList();
}
