using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using StarlightCode.Models;

namespace StarlightCode.Services;

public sealed class ModelCatalogService
{
    private const string CacheFile = "model-cache.json";
    private readonly LocalStore _store;
    private readonly ProtocolRegistry _protocols;
    private readonly object _sync = new();
    private Dictionary<string, List<ModelInfo>> _cache;

    public ModelCatalogService(LocalStore store, ProtocolRegistry protocols)
    {
        _store = store;
        _protocols = protocols;
        _cache = _store.Load<Dictionary<string, List<ModelInfo>>>(CacheFile, new Dictionary<string, List<ModelInfo>>());
    }

    public async Task<IReadOnlyList<ModelInfo>> FetchModelsAsync(ApiProfile profile, bool forceRefresh = false, CancellationToken ct = default)
    {
        string key = CacheKey(profile);
        if (!forceRefresh)
        {
            lock (_sync)
            {
                if (_cache.TryGetValue(key, out List<ModelInfo>? cached) && cached.Count > 0)
                {
                    return cached;
                }
            }
        }

        IReadOnlyList<ModelInfo> models = await _protocols.Get(profile.Protocol).FetchModelsAsync(profile, ct).ConfigureAwait(false);
        lock (_sync)
        {
            _cache[key] = models.ToList();
            _store.Save(CacheFile, _cache);
        }
        return models;
    }

    public void Invalidate(ApiProfile profile)
    {
        lock (_sync)
        {
            _cache.Remove(CacheKey(profile));
            _store.Save(CacheFile, _cache);
        }
    }

    public static string ResolveDefaultModel(IEnumerable<ModelInfo> models, string preferred)
    {
        List<ModelInfo> list = models.ToList();
        if (list.Count == 0)
        {
            return string.Empty;
        }

        if (!string.IsNullOrWhiteSpace(preferred) &&
            list.Any(m => string.Equals(m.Id, preferred, StringComparison.OrdinalIgnoreCase)))
        {
            return preferred;
        }

        string[] preferredTokens =
        {
            "gpt-4o-mini", "deepseek-chat", "qwen-plus", "claude-sonnet",
            "glm-4-flash", "doubao", "gpt-4o", "sonnet", "mini", "flash"
        };

        foreach (string token in preferredTokens)
        {
            ModelInfo? matched = list.FirstOrDefault(m => m.Id.Contains(token, StringComparison.OrdinalIgnoreCase));
            if (matched is not null)
            {
                return matched.Id;
            }
        }

        return list[0].Id;
    }

    private static string CacheKey(ApiProfile profile)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(profile.ApiKey));
        string keyHash = Convert.ToHexString(hash)[..12];
        return $"{profile.Protocol}|{profile.NormalizedBaseUrl}|{profile.ResolveModelsUrl()}|{keyHash}";
    }
}
