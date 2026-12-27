using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using StarlightCode.Models;

namespace StarlightCode.Services;

internal static class ProtocolHttpHelper
{
    public static HttpClient CreateClient(ApiProfile profile)
    {
        if (string.IsNullOrWhiteSpace(profile.BaseUrl))
        {
            throw new ConnectionException("API 地址不能为空，请填写服务地址后重试。");
        }

        if (!Uri.TryCreate(profile.NormalizedBaseUrl, UriKind.Absolute, out Uri? uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new ConnectionException("API 地址格式无效，需为 http:// 或 https:// 开头的完整地址。");
        }

        HttpClient client = new()
        {
            Timeout = TimeSpan.FromSeconds(Math.Clamp(profile.TimeoutSeconds, 10, 600))
        };
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        client.DefaultRequestHeaders.UserAgent.ParseAdd("StarlightCode/1.0");

        if (!string.IsNullOrWhiteSpace(profile.ApiKey))
        {
            if (profile.Protocol == ApiProtocol.Anthropic)
            {
                client.DefaultRequestHeaders.TryAddWithoutValidation("x-api-key", profile.ApiKey);
                client.DefaultRequestHeaders.TryAddWithoutValidation("anthropic-version", "2023-06-01");
            }
            else
            {
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", profile.ApiKey);
            }
        }

        foreach (KeyValuePair<string, string> header in profile.ExtraHeaders)
        {
            if (string.IsNullOrWhiteSpace(header.Key) || string.IsNullOrWhiteSpace(header.Value))
            {
                continue;
            }
            client.DefaultRequestHeaders.TryAddWithoutValidation(header.Key.Trim(), header.Value.Trim());
        }

        return client;
    }

    public static async Task<string> EnsureSuccessAsync(HttpResponseMessage response, string apiKey, CancellationToken ct)
    {
        string body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (response.IsSuccessStatusCode)
        {
            return body;
        }

        string detail = ExtractErrorMessage(body);
        string status = $"HTTP {(int)response.StatusCode} ({response.ReasonPhrase})";
        string hint = response.StatusCode switch
        {
            System.Net.HttpStatusCode.Unauthorized => "API KEY 无效、已过期或未填写。",
            System.Net.HttpStatusCode.Forbidden => "当前密钥无权限访问该服务或模型。",
            System.Net.HttpStatusCode.NotFound => "接口路径不存在，请核对 API 地址与自定义路径。",
            System.Net.HttpStatusCode.TooManyRequests => "请求频率或额度受限，请稍后重试。",
            _ => string.Empty
        };

        string message = $"连接失败：{status}";
        if (!string.IsNullOrWhiteSpace(hint))
        {
            message += $"；{hint}";
        }
        if (!string.IsNullOrWhiteSpace(detail))
        {
            message += $"；服务端返回：{detail}";
        }
        message = Sanitize(message, apiKey);
        throw new ConnectionException(message);
    }

    public static string ExtractErrorMessage(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return string.Empty;
        }

        try
        {
            using JsonDocument doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("error", out JsonElement error))
            {
                if (error.ValueKind == JsonValueKind.String)
                {
                    return Trim(error.GetString());
                }
                if (error.ValueKind == JsonValueKind.Object)
                {
                    if (error.TryGetProperty("message", out JsonElement msg))
                    {
                        return Trim(msg.GetString());
                    }
                    if (error.TryGetProperty("type", out JsonElement type))
                    {
                        return Trim(type.GetString());
                    }
                }
            }
            if (doc.RootElement.TryGetProperty("message", out JsonElement message))
            {
                return Trim(message.GetString());
            }
        }
        catch (JsonException)
        {
        }

        return Trim(body);
    }

    public static string Sanitize(string text, string apiKey)
    {
        string result = text;
        if (!string.IsNullOrEmpty(apiKey))
        {
            result = result.Replace(apiKey, "[已隐藏]", StringComparison.Ordinal);
        }
        return result.Length > 1200 ? result[..1200] + "..." : result;
    }

    public static async IAsyncEnumerable<string> ReadSseLinesAsync(
        Stream stream,
        string apiKey,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        using StreamReader reader = new(stream, Encoding.UTF8);
        string? line;
        while ((line = await reader.ReadLineAsync(ct).ConfigureAwait(false)) is not null)
        {
            yield return Sanitize(line, apiKey);
        }
    }

    private static string Trim(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }
        string trimmed = value.Trim();
        return trimmed.Length > 500 ? trimmed[..500] + "..." : trimmed;
    }
}
