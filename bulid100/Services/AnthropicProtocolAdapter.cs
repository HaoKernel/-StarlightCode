using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using StarlightCode.Models;

namespace StarlightCode.Services;

public sealed class AnthropicProtocolAdapter : IAIProtocolAdapter
{
    public ApiProtocol Protocol => ApiProtocol.Anthropic;

    public async Task<IReadOnlyList<ModelInfo>> FetchModelsAsync(ApiProfile profile, CancellationToken cancellationToken = default)
    {
        using HttpClient client = ProtocolHttpHelper.CreateClient(profile);
        using HttpResponseMessage response = await client.GetAsync(profile.ResolveModelsUrl(), cancellationToken).ConfigureAwait(false);
        string body = await ProtocolHttpHelper.EnsureSuccessAsync(response, profile.ApiKey, cancellationToken).ConfigureAwait(false);

        try
        {
            using JsonDocument doc = JsonDocument.Parse(body);
            if (!doc.RootElement.TryGetProperty("data", out JsonElement data) || data.ValueKind != JsonValueKind.Array)
            {
                throw new ConnectionException("模型列表响应格式无法识别，请确认服务兼容 Anthropic /v1/models 接口。");
            }

            List<ModelInfo> models = new();
            foreach (JsonElement item in data.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }
                string? id = GetString(item, "id");
                if (string.IsNullOrWhiteSpace(id))
                {
                    continue;
                }
                models.Add(new ModelInfo
                {
                    Id = id,
                    DisplayName = GetString(item, "display_name") ?? id,
                    OwnedBy = GetString(item, "created_by")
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
        using HttpRequestMessage request = new(HttpMethod.Post, profile.ResolveChatUrl()) { Content = content };
        request.Headers.Accept.Add(new System.Net.Http.Headers.MediaTypeWithQualityHeaderValue("text/event-stream"));
        using HttpResponseMessage response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            await ProtocolHttpHelper.EnsureSuccessAsync(response, profile.ApiKey, cancellationToken).ConfigureAwait(false);
        }

        Dictionary<int, ToolAccumulator> accumulators = new();
        await using Stream stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        string? mediaType = response.Content.Headers.ContentType?.MediaType;
        if (string.Equals(mediaType, "text/event-stream", StringComparison.OrdinalIgnoreCase))
        {
            await foreach (ChatStreamChunk chunk in ParseEventsAsync(stream, accumulators, profile.ApiKey, cancellationToken).ConfigureAwait(false))
            {
                yield return chunk;
            }
        }
        else
        {
            string raw = ProtocolHttpHelper.Sanitize(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false), profile.ApiKey);
            await using MemoryStream buffer = new(Encoding.UTF8.GetBytes(raw));
            await foreach (ChatStreamChunk chunk in ParseEventsAsync(buffer, accumulators, profile.ApiKey, cancellationToken).ConfigureAwait(false))
            {
                yield return chunk;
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
        string systemPrompt = string.Join("\n\n", messages
            .Where(m => m.Role == MessageRole.System && !string.IsNullOrWhiteSpace(m.Content))
            .Select(m => m.Content));

        List<(string Role, List<object> Blocks)> merged = new();
        foreach (ChatMessage msg in messages)
        {
            if (msg.Role == MessageRole.System)
            {
                continue;
            }

            string role = msg.Role == MessageRole.Assistant ? "assistant" : "user";
            List<object> blocks = new();
            if (msg.Role == MessageRole.Tool)
            {
                blocks.Add(new
                {
                    type = "tool_result",
                    tool_use_id = msg.ToolCallId ?? string.Empty,
                    content = msg.Content
                });
            }
            else if (msg.Role == MessageRole.Assistant && msg.ToolCalls.Count > 0)
            {
                if (!string.IsNullOrEmpty(msg.Content))
                {
                    blocks.Add(new { type = "text", text = msg.Content });
                }
                foreach (ToolCallRequest tc in msg.ToolCalls)
                {
                    blocks.Add(new
                    {
                        type = "tool_use",
                        id = tc.Id,
                        name = tc.Name,
                        input = ParseJsonObject(tc.ArgumentsJson)
                    });
                }
            }
            else if (!string.IsNullOrWhiteSpace(msg.Content))
            {
                blocks.Add(new { type = "text", text = msg.Content });
            }

            if (blocks.Count == 0)
            {
                continue;
            }

            if (merged.Count > 0 && merged[^1].Role == role)
            {
                merged[^1].Blocks.AddRange(blocks);
            }
            else
            {
                merged.Add((role, blocks));
            }
        }

        Dictionary<string, object?> body = new()
        {
            ["model"] = model,
            ["messages"] = merged.Select(m => new { role = m.Role, content = m.Blocks }).ToArray(),
            ["max_tokens"] = profile.MaxTokens > 0 ? profile.MaxTokens : 4096,
            ["temperature"] = Math.Clamp(profile.Temperature, 0, 1),
            ["stream"] = true
        };

        if (!string.IsNullOrWhiteSpace(systemPrompt))
        {
            body["system"] = systemPrompt;
        }

        if (tools.Count > 0 && profile.EnableTools)
        {
            body["tools"] = tools.Select(t => new
            {
                name = t.Name,
                description = t.Description,
                input_schema = JsonDocument.Parse(t.ParametersJson).RootElement
            }).ToArray();
        }

        return body;
    }

    private static async IAsyncEnumerable<ChatStreamChunk> ParseEventsAsync(
        Stream stream,
        Dictionary<int, ToolAccumulator> accumulators,
        string apiKey,
        [EnumeratorCancellation] CancellationToken ct)
    {
        string? eventName = null;
        StringBuilder dataBuffer = new();

        await foreach (string line in ProtocolHttpHelper.ReadSseLinesAsync(stream, apiKey, ct).ConfigureAwait(false))
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                if (dataBuffer.Length > 0)
                {
                    ChatStreamChunk? chunk = ParseEvent(eventName, dataBuffer.ToString(), accumulators, apiKey);
                    if (chunk is not null)
                    {
                        yield return chunk;
                    }
                    eventName = null;
                    dataBuffer.Clear();
                }
                continue;
            }

            if (line.StartsWith("event:", StringComparison.Ordinal))
            {
                eventName = line[6..].Trim();
            }
            else if (line.StartsWith("data:", StringComparison.Ordinal))
            {
                dataBuffer.Append(line[5..].TrimStart());
            }
        }

        if (dataBuffer.Length > 0)
        {
            ChatStreamChunk? tail = ParseEvent(eventName, dataBuffer.ToString(), accumulators, apiKey);
            if (tail is not null)
            {
                yield return tail;
            }
        }
    }

    private static ChatStreamChunk? ParseEvent(
        string? eventName,
        string data,
        Dictionary<int, ToolAccumulator> accumulators,
        string apiKey)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(data);
            JsonElement root = doc.RootElement;
            string type = eventName ?? GetString(root, "type") ?? string.Empty;

            if (type.Equals("error", StringComparison.OrdinalIgnoreCase) || type.Equals("error_event", StringComparison.OrdinalIgnoreCase))
            {
                throw new ConnectionException($"服务返回错误：{ProtocolHttpHelper.ExtractErrorMessage(data)}");
            }

            ChatStreamChunk chunk = new();

            switch (type)
            {
                case "message_start":
                    if (root.TryGetProperty("message", out JsonElement message) &&
                        message.TryGetProperty("usage", out JsonElement usage) &&
                        usage.TryGetProperty("input_tokens", out JsonElement input))
                    {
                        chunk.InputTokens = input.GetInt32();
                    }
                    break;

                case "content_block_start":
                    if (root.TryGetProperty("index", out JsonElement blockIndex) &&
                        blockIndex.TryGetInt32(out int index) &&
                        root.TryGetProperty("content_block", out JsonElement block) &&
                        string.Equals(GetString(block, "type"), "tool_use", StringComparison.OrdinalIgnoreCase))
                    {
                        accumulators[index] = new ToolAccumulator
                        {
                            Id = GetString(block, "id") ?? string.Empty,
                            Name = GetString(block, "name") ?? string.Empty
                        };
                    }
                    break;

                case "content_block_delta":
                    if (root.TryGetProperty("delta", out JsonElement delta))
                    {
                        string? deltaType = GetString(delta, "type");
                        if (deltaType == "text_delta")
                        {
                            chunk.TextDelta = GetString(delta, "text");
                        }
                        else if (deltaType == "input_json_delta" &&
                                 root.TryGetProperty("index", out JsonElement deltaIndex) &&
                                 deltaIndex.TryGetInt32(out int toolIndex))
                        {
                            if (!accumulators.TryGetValue(toolIndex, out ToolAccumulator? acc))
                            {
                                acc = new ToolAccumulator();
                                accumulators[toolIndex] = acc;
                            }
                            acc.Arguments.Append(GetString(delta, "partial_json"));
                        }
                    }
                    break;

                case "message_delta":
                    if (root.TryGetProperty("usage", out JsonElement outUsage) &&
                        outUsage.TryGetProperty("output_tokens", out JsonElement output))
                    {
                        chunk.OutputTokens = output.GetInt32();
                    }
                    break;
            }

            return chunk.TextDelta is null && chunk.InputTokens is null && chunk.OutputTokens is null ? null : chunk;
        }
        catch (JsonException ex)
        {
            throw new ConnectionException($"流式响应解析失败：{ProtocolHttpHelper.Sanitize(data, apiKey)}", ex);
        }
    }

    private static JsonElement ParseJsonObject(string json)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(json) ? "{}" : json);
            return doc.RootElement.ValueKind == JsonValueKind.Object
                ? doc.RootElement.Clone()
                : JsonDocument.Parse("{}").RootElement.Clone();
        }
        catch (JsonException)
        {
            return JsonDocument.Parse("{}").RootElement.Clone();
        }
    }

    private static string? GetString(JsonElement element, string property)
    {
        return element.ValueKind == JsonValueKind.Object &&
               element.TryGetProperty(property, out JsonElement value) &&
               value.ValueKind == JsonValueKind.String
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
            return new ToolCallRequest
            {
                Id = string.IsNullOrEmpty(Id) ? "toolu_" + Guid.NewGuid().ToString("N")[..8] : Id,
                Name = Name,
                ArgumentsJson = string.IsNullOrEmpty(args) ? "{}" : args
            };
        }
    }
}
