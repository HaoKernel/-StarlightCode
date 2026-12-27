using System.Text.Json.Serialization;

namespace StarlightCode.Models;

public enum ApiProtocol
{
    OpenAICompatible,
    Anthropic
}

public sealed class ApiProfile
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "新服务配置";
    public string BaseUrl { get; set; } = "https://api.openai.com/v1";
    [JsonIgnore]
    public string ApiKey { get; set; } = string.Empty;
    public string EncryptedApiKey { get; set; } = string.Empty;
    public ApiProtocol Protocol { get; set; } = ApiProtocol.OpenAICompatible;
    public string DefaultModel { get; set; } = string.Empty;
    public double Temperature { get; set; } = 0.7;
    public int MaxTokens { get; set; } = 2048;
    public int TimeoutSeconds { get; set; } = 60;
    public string ChatPath { get; set; } = string.Empty;
    public string ModelsPath { get; set; } = string.Empty;
    public Dictionary<string, string> ExtraHeaders { get; set; } = new();
    public bool EnableTools { get; set; } = true;
    public DateTime UpdatedAt { get; set; } = DateTime.Now;

    public string NormalizedBaseUrl => BaseUrl.Trim().TrimEnd('/');

    public string ResolveChatUrl()
    {
        bool custom = !string.IsNullOrWhiteSpace(ChatPath);
        string path = custom ? ChatPath.Trim().TrimStart('/') : "chat/completions";
        if (Protocol == ApiProtocol.Anthropic && !custom && !NormalizedBaseUrl.EndsWith("/v1", StringComparison.OrdinalIgnoreCase))
        {
            path = "v1/" + path;
        }
        return $"{NormalizedBaseUrl}/{path}";
    }

    public string ResolveModelsUrl()
    {
        bool custom = !string.IsNullOrWhiteSpace(ModelsPath);
        string path = custom ? ModelsPath.Trim().TrimStart('/') : "models";
        if (Protocol == ApiProtocol.Anthropic && !custom && !NormalizedBaseUrl.EndsWith("/v1", StringComparison.OrdinalIgnoreCase))
        {
            path = "v1/" + path;
        }
        return $"{NormalizedBaseUrl}/{path}";
    }

    public ApiProfile Clone()
    {
        return new ApiProfile
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = Name + " 副本",
            BaseUrl = BaseUrl,
            ApiKey = ApiKey,
            EncryptedApiKey = EncryptedApiKey,
            Protocol = Protocol,
            DefaultModel = DefaultModel,
            Temperature = Temperature,
            MaxTokens = MaxTokens,
            TimeoutSeconds = TimeoutSeconds,
            ChatPath = ChatPath,
            ModelsPath = ModelsPath,
            ExtraHeaders = new Dictionary<string, string>(ExtraHeaders),
            EnableTools = EnableTools,
            UpdatedAt = DateTime.Now
        };
    }
}
