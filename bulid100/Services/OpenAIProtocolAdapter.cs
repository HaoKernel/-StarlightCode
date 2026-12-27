using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using StarlightCode.Models;

namespace StarlightCode.Services;

public sealed class OpenAIProtocolAdapter : IAIProtocolAdapter
{
    public ApiProtocol Protocol => ApiProtocol.OpenAICompatible;

    public async Task<IReadOnlyList<ModelInfo>> FetchModelsAsync(ApiProfile profile, CancellationToken cancellationToken = default)
    {
        using HttpClient client = ProtocolHttpHelper.CreateClient(profile);
        using HttpResponseMessage response = await client.GetAsync(profile.ResolveModelsUrl(), cancellationToken).ConfigureAwait(false);
        string body = await ProtocolHttpHelper.EnsureSuccessAsync(response, profile.ApiKey, cancellationToken).ConfigureAwait(false);

        try
        {
            using JsonDocument doc = JsonDocument.Parse(body);
            JsonElement root = doc.RootElement;
            JsonElement array = default;
            bool found = false;

            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("data", out array) && array.ValueKind == JsonValueKind.Array)
            {
                found = true;
            }
            else if (root.ValueKind == JsonValueKind.Array)
            {
                array = root;
                found = true;
            }
            else if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("models", out array) && array.ValueKind == JsonValueKind.Array)
            {
                found = true;
            }

            if (!found)
            {
                throw new ConnectionException("模型列表响应格式无法识别，请确认服务兼容 OpenAI /models 接口。");
            }

            List<ModelInfo> models = new();
            foreach (JsonElement item in array.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                string? id = GetString(item, "id") ?? GetString(item, "name") ?? GetString(item, "model");
                if (string.IsNullOrWhiteSpace(id))
                {
                    continue;
                }

                models.Add(new ModelInfo
                {
                    Id = id,
                    DisplayName = GetString(item, "display_name") ?? GetString(item, "displayName") ?? id,
                    OwnedBy = GetString(item, "owned_by")
                });
            }

            if (models.Count == 0)
            {
                throw new ConnectionException("连接成功，但服务返回的模型列表为空。");
            }

            return models
                .GroupBy(m => m.Id, StringComparer.Ordinal)
                .Select(g => g.First())
                .OrderBy(m => m.Id, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (JsonException ex)
        {
            throw new ConnectionException("模型列表解析失败，服务返回内容不是有效 JSON。", ex);
        }
        catch (HttpRequestException ex)
        {
            throw new ConnectionException($"无法连接到 {profile.NormalizedBaseUrl}：{ex.Message}", ex);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ConnectionException($"连接超时（{profile.TimeoutSeconds} 秒），请检查地址与网络。", ex);
        }
    }

    public async IAsyncEnumerable<ChatStreamChunk> StreamChatAsync(
        ApiProfile profile,
        string model,
        IReadOnlyList<ChatMessage> messages,
        IReadOnlyList<ToolDefinition> tools,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        using HttpClient client = ProtocolHttpHelper.CreateClient(profile);
        object payload = BuildPayload(profile, model, messages, tools);
        string json = JsonSerializer.Serialize(payload);
        using StringContent content = new(json, Encoding.UTF8, "application/json");
        content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json") { CharSet = "utf-8" };

        using HttpRequestMessage request = new(HttpMethod.Post, profile.ResolveChatUrl()) { Content = content };
        request.Headers.Accept.Add(new System.Net.Http.Headers.MediaTypeWithQualityHeaderValue("text/event-stream"));
        using HttpResponseMessage response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            await ProtocolHttpHelper.EnsureSuccessAsync(response, profile.ApiKey, cancellationToken).ConfigureAwait(false);
        }

        Dictionary<int, ToolAccumulator> accumulators = new();
        string? mediaType = response.Content.Headers.ContentType?.MediaType;
        if (string.Equals(mediaType, "text/event-stream", StringComparison.OrdinalIgnoreCase))
        {
            await using Stream stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            await foreach (ChatStreamChunk chunk in ParseSseStreamAsync(stream, accumulators, profile.ApiKey, cancellationToken).ConfigureAwait(false))
            {
                yield return chunk;
            }
        }
        else
        {
            string rawResponse = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            rawResponse = ProtocolHttpHelper.Sanitize(rawResponse, profile.ApiKey);
            if (rawResponse.Contains("data:", StringComparison.Ordinal))
            {
                await using MemoryStream buffer = new(Encoding.UTF8.GetBytes(rawResponse));
                await foreach (ChatStreamChunk chunk in ParseSseStreamAsync(buffer, accumulators, profile.ApiKey, cancellationToken).ConfigureAwait(false))
                {
                    yield return chunk;
                }
            }
            else
            {
                ChatStreamChunk? single = ParseNonStreaming(rawResponse, profile.ApiKey);
                if (single is not null)
                {
                    yield return single;
                }
            }
        }

        if (accumulators.Count > 0)
        {
            yield return new ChatStreamChunk
            {
                ToolCalls = accumulators
                    .OrderBy(kv => kv.Key)
                    .Select(kv => kv.Value.ToRequest())
                    .ToList()
            };
        }
    }

    private static object BuildPayload(ApiProfile profile, string model, IReadOnlyList<ChatMessage> messages, IReadOnlyList<ToolDefinition> tools)
    {
        List<object> formatted = new();
        foreach (ChatMessage msg in messages)
        {
            if (msg.Role == MessageRole.Tool)
            {
                formatted.Add(new
                {
                    role = "tool",
                    tool_call_id = msg.ToolCallId ?? string.Empty,
                    content = msg.Content
                });
            }
            else if (msg.Role == MessageRole.Assistant && msg.ToolCalls.Count > 0)
            {
                formatted.Add(new
                {
                    role = "assistant",
                    content = string.IsNullOrEmpty(msg.Content) ? null : msg.Content,
                    tool_calls = msg.ToolCalls.Select(tc => new
                    {
                        id = tc.Id,
                        type = "function",
                        function = new { name = tc.Name, arguments = tc.ArgumentsJson }
                    }).ToArray()
                });
            }
            else
            {
                formatted.Add(new
                {
                    role = msg.Role switch
                    {
                        MessageRole.System => "system",
                        MessageRole.User => "user",
                        _ => "assistant"
                    },
                    content = msg.Content
                });
            }
        }

        Dictionary<string, object?> body = new()
        {
            ["model"] = model,
            ["messages"] = formatted,
            ["stream"] = true,
            ["temperature"] = Math.Clamp(profile.Temperature, 0, 2)
        };

        if (profile.MaxTokens > 0)
        {
            body["max_tokens"] = profile.MaxTokens;
        }

        if (tools.Count > 0 && profile.EnableTools)
        {
            body["tools"] = tools.Select(t => new
            {
                type = "function",
                function = new
                {
                    name = t.Name,
                    description = t.Description,
                    parameters = JsonDocument.Parse(t.ParametersJson).RootElement
                }
            }).ToArray();
            body["tool_choice"] = "auto";
        }

        return body;
    }

    private static async IAsyncEnumerable<ChatStreamChunk> ParseSseStreamAsync(
        Stream stream,
        Dictionary<int, ToolAccumulator> accumulators,
        string apiKey,
        [EnumeratorCancellation] CancellationToken ct)
    {
        StringBuilder dataBuffer = new();
        await foreach (string line in ProtocolHttpHelper.ReadSseLinesAsync(stream, apiKey, ct).ConfigureAwait(false))
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                if (dataBuffer.Length > 0)
                {
                    ChatStreamChunk? chunk = ParseSseData(dataBuffer.ToString(), accumulators, apiKey);
                    if (chunk is not null)
                    {
                        yield return chunk;
                    }
                    dataBuffer.Clear();
                }
                continue;
            }

            if (line.StartsWith("data:", StringComparison.Ordinal))
            {
                dataBuffer.Append(line[5..].TrimStart());
            }
        }

        if (dataBuffer.Length > 0)
        {
            ChatStreamChunk? tail = ParseSseData(dataBuffer.ToString(), accumulators, apiKey);
            if (tail is not null)
            {
                yield return tail;
            }
        }
    }

    private static ChatStreamChunk? ParseSseData(string data, Dictionary<int, ToolAccumulator> accumulators, string apiKey)
    {
        if (data == "[DONE]")
        {
            return null;
        }

        try
        {
            using JsonDocument doc = JsonDocument.Parse(data);
            JsonElement root = doc.RootElement;
            if (root.TryGetProperty("error", out JsonElement error))
            {
                throw new ConnectionException($"服务返回错误：{ProtocolHttpHelper.ExtractErrorMessage(error.GetRawText())}");
            }

            if (!root.TryGetProperty("choices", out JsonElement choices) || choices.ValueKind != JsonValueKind.Array || choices.GetArrayLength() == 0)
            {
                return null;
            }

            JsonElement choice = choices[0];
            ChatStreamChunk chunk = new();

            if (choice.TryGetProperty("delta", out JsonElement delta) && delta.ValueKind == JsonValueKind.Object)
            {
                if (delta.TryGetProperty("content", out JsonElement content) && content.ValueKind == JsonValueKind.String)
                {
                    chunk.TextDelta = content.GetString();
                }
                if (delta.TryGetProperty("tool_calls", out JsonElement toolCalls) && toolCalls.ValueKind == JsonValueKind.Array)
                {
                    foreach (JsonElement tc in toolCalls.EnumerateArray())
                    {
                        int index = tc.TryGetProperty("index", out JsonElement idx) && idx.TryGetInt32(out int i) ? i : 0;
                        if (!accumulators.TryGetValue(index, out ToolAccumulator? acc))
                        {
                            acc = new ToolAccumulator();
                            accumulators[index] = acc;
                        }
                        if (tc.TryGetProperty("id", out JsonElement id) && id.ValueKind == JsonValueKind.String && !string.IsNullOrEmpty(id.GetString()))
                        {
                            acc.Id = id.GetString()!;
                        }
                        if (tc.TryGetProperty("function", out JsonElement fn) && fn.ValueKind == JsonValueKind.Object)
                        {
                            if (fn.TryGetProperty("name", out JsonElement name) && name.ValueKind == JsonValueKind.String)
                            {
                                acc.Name += name.GetString();
                            }
                            if (fn.TryGetProperty("arguments", out JsonElement args) && args.ValueKind == JsonValueKind.String)
                            {
                                acc.Arguments.Append(args.GetString());
                            }
                        }
                    }
                }
            }
            else if (choice.TryGetProperty("message", out JsonElement message) && message.ValueKind == JsonValueKind.Object)
            {
                if (message.TryGetProperty("content", out JsonElement content) && content.ValueKind == JsonValueKind.String)
                {
                    chunk.TextDelta = content.GetString();
                }
                if (message.TryGetProperty("tool_calls", out JsonElement toolCalls) && toolCalls.ValueKind == JsonValueKind.Array)
                {
                    List<ToolCallRequest> calls = new();
                    foreach (JsonElement tc in toolCalls.EnumerateArray())
                    {
                        ToolAccumulator acc = new();
                        if (tc.TryGetProperty("id", out JsonElement id))
                        {
                            acc.Id = id.GetString() ?? string.Empty;
                        }
                        if (tc.TryGetProperty("function", out JsonElement fn))
                        {
                            acc.Name = GetString(fn, "name") ?? string.Empty;
                            acc.Arguments.Append(GetString(fn, "arguments") ?? "{}");
                        }
                        calls.Add(acc.ToRequest());
                    }
                    chunk.ToolCalls = calls;
                }
            }

            if (root.TryGetProperty("usage", out JsonElement usage) && usage.ValueKind == JsonValueKind.Object)
            {
                if (usage.TryGetProperty("prompt_tokens", out JsonElement pt) && pt.TryGetInt32(out int input))
                {
                    chunk.InputTokens = input;
                }
                if (usage.TryGetProperty("completion_tokens", out JsonElement ct) && ct.TryGetInt32(out int output))
                {
                    chunk.OutputTokens = output;
                }
            }

            return chunk.TextDelta is null && chunk.ToolCalls is null && chunk.InputTokens is null && chunk.OutputTokens is null
                ? null
                : chunk;
        }
        catch (JsonException ex)
        {
            throw new ConnectionException($"流式响应解析失败：{ProtocolHttpHelper.Sanitize(data, apiKey)}", ex);
        }
    }

    private static ChatStreamChunk? ParseNonStreaming(string body, string apiKey)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("error", out JsonElement error))
            {
                throw new ConnectionException($"服务返回错误：{ProtocolHttpHelper.ExtractErrorMessage(error.GetRawText())}");
            }
            Dictionary<int, ToolAccumulator> acc = new();
            return ParseSseData(body, acc, apiKey);
        }
        catch (JsonException ex)
        {
            throw new ConnectionException($"响应解析失败：{ProtocolHttpHelper.Sanitize(body, apiKey)}", ex);
        }
    }

    private static string? GetString(JsonElement element, string property)
    {
        return element.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
    }

    private sealed class ToolAccumulator
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public StringBuilder Arguments { get; } = new();

        public ToolCallRequest ToRequest()
        {
            string args = Arguments.ToString().Trim();
            if (string.IsNullOrEmpty(args))
            {
                args = "{}";
            }
            return new ToolCallRequest
            {
                Id = string.IsNullOrEmpty(Id) ? "call_" + Guid.NewGuid().ToString("N")[..8] : Id,
                Name = Name,
                ArgumentsJson = args
            };
        }
    }
}
