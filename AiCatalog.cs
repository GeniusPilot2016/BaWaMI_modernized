using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Bawami;

internal sealed record AiModel(
    string Id,
    string Name,
    bool SupportsExtendedThinking)
{
    // Empty: metadata unavailable.
    // enabled: thinking supported.
    // adaptive: adaptive thinking.
    // none: explicitly unsupported.

    public string ThinkingMode { get; init; } = string.Empty;

    public string BaseModelId { get; init; } = string.Empty;

    public override string ToString() => Name;
}

internal static class AiCatalog
{
    static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false })
        { MaxResponseContentBufferSize = 16 * 1024 * 1024 };

    static string? Text(JsonElement obj, string field) =>
        obj.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()?.Trim() : null;

    static bool Includes(JsonElement obj, string field, string value) =>
        obj.TryGetProperty(field,out var items) && items.ValueKind==JsonValueKind.Array &&
        items.EnumerateArray().Any(x => x.ValueKind==JsonValueKind.String &&
            string.Equals(x.GetString(),value,StringComparison.OrdinalIgnoreCase));

    static bool TextOnly(JsonElement obj,string field) =>
        Includes(obj,field,"text") && obj.GetProperty(field).GetArrayLength()==1;

    static bool AllowsText(JsonElement item)
    {
        foreach (string field in new[] { "input_modalities","inputModalities","supportedInputModalities" })
            if (item.TryGetProperty(field,out _) && !Includes(item,field,"text")) return false;
        foreach (string field in new[] { "output_modalities","outputModalities","supportedOutputModalities" })
            if (item.TryGetProperty(field,out _) && !TextOnly(item,field)) return false;
        return true;
    }

    // Catalogue IDs are the fallback for providers that omit modality metadata.
    static readonly HashSet<string> Specialized = new(StringComparer.OrdinalIgnoreCase)
    {
        "image","images","imagen","audio","speech","music","lyria","video","veo","tts","stt",
        "transcribe","transcription","embedding","embed","embeddings","moderation","realtime",
        "live","whisper","sora","omni","rerank","reranker","dall","robotics","research","computer",
        "search","banana","instruct","codex","diarize","translation","vocoder","voice","imagine"
    };

    // ---------------------------------------------------------
    // GOOGLE THINKING CAPABILITY METADATA
    // ---------------------------------------------------------

    static string GetGeminiThinkingModeFromApi(JsonElement modelInfo)
    {
        if (modelInfo.ValueKind != JsonValueKind.Object ||
            !modelInfo.TryGetProperty(
                "thinking",
                out JsonElement thinking))
        {
            return string.Empty;
        }

        return thinking.ValueKind switch
        {
            JsonValueKind.True => "enabled",
            JsonValueKind.False => "none",
            _ => string.Empty
        };
    }

    static bool IsGeminiThinkingBudgetModel(string modelName)
    {
        return Regex.IsMatch(
            modelName ?? string.Empty,
            @"^(?:models/)?gemini-2\.5-(?:pro|flash)(?:-|$)",
            RegexOptions.IgnoreCase);
    }

    static bool IsGeminiThinkingLevelModel(string modelName)
    {
        Match match = Regex.Match(
            modelName ?? string.Empty,
            @"^(?:models/)?gemini-(?<major>\d+)(?:[.\-]|$)",
            RegexOptions.IgnoreCase);

        return match.Success &&
               int.TryParse(
                   match.Groups["major"].Value,
                   out int major) &&
               major >= 3;
    }

    // ---------------------------------------------------------
    // GEMINI METADATA-FIRST DETECTION
    // ---------------------------------------------------------

    static bool SupportsGeminiThinking(
        string modelId,
        string thinkingMode,
        string baseModelId)
    {
        // Explicit API metadata takes priority.
        switch (thinkingMode.ToLowerInvariant())
        {
            case "enabled":
            case "adaptive":
                return true;

            case "none":
                return false;
        }

        // Use Google's baseModelId when available.
        string id = string.IsNullOrWhiteSpace(baseModelId)
            ? modelId
            : baseModelId;

        // Model-family fallback when metadata is absent.
        return IsGeminiThinkingBudgetModel(id) ||
               IsGeminiThinkingLevelModel(id);
    }

    // ---------------------------------------------------------
    // ALL PROVIDERS
    // ---------------------------------------------------------

    internal static bool SupportsExtendedThinking(
        AiProvider provider,
        string id)
    {
        string family = id.ToLowerInvariant();

        return provider switch
        {
            AiProvider.Google =>
                IsGeminiThinkingBudgetModel(id) ||
                IsGeminiThinkingLevelModel(id),

            AiProvider.Anthropic =>
                family.Contains("3-7") ||
                family.StartsWith("claude-4") ||
                family.Contains("sonnet-4") ||
                family.Contains("opus-4") ||
                family.Contains("haiku-4"),

            AiProvider.OpenAI =>
                family.StartsWith("o1") ||
                family.StartsWith("o3") ||
                family.StartsWith("o4") ||
                family.StartsWith("gpt-5"),

            AiProvider.OpenRouter =>
                family.Contains("/o1") ||
                family.Contains("/o3") ||
                family.Contains("/o4") ||
                family.Contains("gpt-5") ||
                family.Contains("claude-3.7") ||
                family.Contains("claude-3-7") ||
                family.Contains("claude-4") ||
                family.Contains("sonnet-4") ||
                family.Contains("opus-4"),

            _ => false
        };
    }

    static bool SupportsExtendedThinking(
        AiProvider provider,
        JsonElement item,
        string id)
    {
        if (provider == AiProvider.OpenRouter &&
            Includes(item, "supported_parameters", "reasoning"))
        {
            return true;
        }

        if (provider == AiProvider.Google)
        {
            string thinkingMode =
                GetGeminiThinkingModeFromApi(item);

            string baseModelId =
                Text(item, "baseModelId") ?? string.Empty;

            return SupportsGeminiThinking(
                id,
                thinkingMode,
                baseModelId);
        }

        return SupportsExtendedThinking(provider, id);
    }

    static bool IsTextModel(AiProvider provider, JsonElement item, string id)
    {
        if (!AllowsText(item)) return false;
        if (provider==AiProvider.OpenRouter)
            return item.TryGetProperty("architecture",out var arch) &&
                arch.ValueKind==JsonValueKind.Object && Includes(arch,"input_modalities","text") &&
                TextOnly(arch,"output_modalities");

        // Fine-tuned IDs contain the base model, owner and suffix. Match the base only.
        string family = id.ToLowerInvariant();
        if (provider==AiProvider.OpenAI && family.StartsWith("ft:",StringComparison.Ordinal))
            family=family.Split(':')[1];
        if (family.Split(new[] {'-','_','/',':'},StringSplitOptions.RemoveEmptyEntries).Any(Specialized.Contains))
            return false;
        return provider switch
        {
            AiProvider.Google => family.StartsWith("gemini-",StringComparison.Ordinal) &&
                Includes(item,"supportedGenerationMethods","generateContent"),
            AiProvider.Anthropic => family.StartsWith("claude-"),
            AiProvider.OpenAI => family.StartsWith("gpt-4") || family.StartsWith("gpt-5") ||
                family.StartsWith("gpt-6") || family.StartsWith("gpt-3.5-turbo") ||
                family.StartsWith("chatgpt-") || family=="o1" || family.StartsWith("o1-") ||
                family=="o3" || family.StartsWith("o3-") || family.StartsWith("o4-"),
            _ => false
        };
    }

    static string Friendly(string id)
    {
        var parts = id.Split('-', StringSplitOptions.RemoveEmptyEntries);
        return string.Join(" ", parts.Select(part => part switch {
            "gpt" => "GPT", "chatgpt" => "ChatGPT", "openai" => "OpenAI",
            _ when part.Length > 1 && part[0]=='o' && char.IsDigit(part[1]) => part,
            _ => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(part)
        }));
    }

    static AiModel? ReadModel(
    AiProvider provider,
    JsonElement item)
    {
        var id = Text(
            item,
            provider == AiProvider.Google ? "name" : "id");

        if (string.IsNullOrWhiteSpace(id))
            return null;

        if (provider == AiProvider.Google &&
            id.StartsWith(
                "models/",
                StringComparison.Ordinal))
        {
            id = id[7..];
        }

        if (!IsTextModel(provider, item, id))
            return null;

        string? name =
            Text(item, "displayName") ??
            Text(item, "display_name") ??
            Text(item, "name");

        if (string.IsNullOrWhiteSpace(name) ||
            name.StartsWith("models/"))
        {
            name = Friendly(id);
        }

        // Preserve Google model metadata.
        string thinkingMode =
            provider == AiProvider.Google
                ? GetGeminiThinkingModeFromApi(item)
                : string.Empty;

        string baseModelId =
            provider == AiProvider.Google
                ? Text(item, "baseModelId") ?? string.Empty
                : string.Empty;

        bool supportsThinking =
            SupportsExtendedThinking(
                provider,
                item,
                id);

        System.Diagnostics.Debug.WriteLine(
            $"[AI Catalog] Provider={provider}, " +
            $"Model={id}, " +
            $"ThinkingMode={thinkingMode}, " +
            $"BaseModelId={baseModelId}, " +
            $"SupportsThinking={supportsThinking}");

        return new AiModel(
            id,
            name,
            supportsThinking)
        {
            ThinkingMode = thinkingMode,
            BaseModelId = baseModelId
        };
    }

    internal static async Task<AiModel[]> ListAsync(AiProvider provider,string key,CancellationToken token)
    {
        string endpoint = provider switch {
            AiProvider.Google => "https://generativelanguage.googleapis.com/v1beta/models?pageSize=100",
            AiProvider.Anthropic => "https://api.anthropic.com/v1/models?limit=100",
            AiProvider.OpenAI => "https://api.openai.com/v1/models",
            AiProvider.OpenRouter => "https://openrouter.ai/api/v1/models?input_modalities=text&output_modalities=text",
            _ => throw new ArgumentOutOfRangeException()
        };
        string? cursor = null;
        var seen = new HashSet<string>();
        var models = new Dictionary<string,AiModel>();
        do
        {
            string suffix = provider switch {
                AiProvider.Google => "&pageToken=", AiProvider.Anthropic => "&after_id=", _ => "?after="
            };
            var url = cursor == null ? endpoint : endpoint + suffix + Uri.EscapeDataString(cursor);
            using var request = new HttpRequestMessage(HttpMethod.Get,url);
            if (provider == AiProvider.Google) request.Headers.Add("x-goog-api-key",key);
            else if (provider == AiProvider.Anthropic)
            {
                request.Headers.Add("x-api-key",key);
                request.Headers.Add("anthropic-version","2023-06-01");
            }
            else request.Headers.Authorization = new("Bearer",key);
            using var response = await Client.SendAsync(request,token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false));
            var root = doc.RootElement;
            foreach (var item in root.GetProperty(provider == AiProvider.Google ? "models":"data").EnumerateArray())
                if (ReadModel(provider,item) is AiModel model) models[model.Id]=model;
            cursor = provider == AiProvider.Google ? Text(root,"nextPageToken") :
                root.TryGetProperty("has_more",out var more) && more.ValueKind==JsonValueKind.True ? Text(root,"last_id") : null;
        } while (!string.IsNullOrEmpty(cursor) && seen.Add(cursor) && seen.Count < 100);
        return models.Values.GroupBy(m=>m.Name,StringComparer.OrdinalIgnoreCase)
            .SelectMany(group=>group.Select(m=>group.Count()==1 ? m : m with { Name=$"{m.Name} ({m.Id})" }))
            .OrderBy(m=>m.Name,StringComparer.CurrentCultureIgnoreCase).ToArray();
    }
}
