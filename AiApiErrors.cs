using System.Text.Json;

namespace Bawami;

internal sealed class AiApiException(int? statusCode, string? providerCode, string diagnostic)
    : Exception(diagnostic)
{
    internal int? StatusCode { get; } = statusCode;
    internal string? ProviderCode { get; } = providerCode;
}

internal static class AiApiErrors
{
    internal static AiApiException FromResponse(int statusCode, string diagnostic) =>
        new(statusCode, ReadCode(diagnostic), diagnostic);

    internal static AiApiException FromPayload(string diagnostic) =>
        new(null, ReadCode(diagnostic), diagnostic);

    static string? ReadCode(string diagnostic)
    {
        try
        {
            using var doc = JsonDocument.Parse(diagnostic);
            var root = doc.RootElement;
            if (root.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.Object)
                root = error;
            foreach (string name in new[] { "status", "code", "type" })
                if (root.TryGetProperty(name, out var value))
                {
                    if (value.ValueKind == JsonValueKind.String) return value.GetString();
                    if (value.ValueKind == JsonValueKind.Number) return value.ToString();
                }
        }
        catch (JsonException) { }
        return null;
    }

    static bool Has(string? code, string value) =>
        code?.Contains(value, StringComparison.OrdinalIgnoreCase) == true;

    internal static (string Title, string Body) Localized(AiApiException error)
    {
        string? code = error.ProviderCode;
        string title, body;
        switch (error.StatusCode)
        {
            case 400:
                if (Has(code, "FAILED_PRECONDITION")) return Pair("Failed precondition", "The request cannot be processed until its required conditions are met.");
                if (Has(code, "OUT_OF_RANGE")) return Pair("Value out of range", "A request value is outside the supported range.");
                return Pair("Invalid request", "The request contains an invalid or unsupported value.");
            case 401: return Pair("Authentication required", "Authentication credentials are missing or invalid.");
            case 402: return Pair("Payment required", "The provider requires an available balance or valid payment method.");
            case 403: return Pair("Permission denied", "The current account is not permitted to use this resource.");
            case 404: return Pair("Resource not found", "The requested model or endpoint could not be found.");
            case 408: return Pair("Request timed out", "The provider did not complete the request in time.");
            case 409: return Has(code, "ALREADY_EXISTS")
                ? Pair("Resource already exists", "The requested resource already exists.")
                : Pair("Request aborted", "The provider could not complete the request because of a conflict.");
            case 413: return Pair("Request too large", "The request exceeds the provider's size limit.");
            case 423: return Pair("Content prohibited", "The request was blocked by the provider's content policy.");
            case 429: return Pair("Resource exhausted", "The provider's rate or usage limit has been reached.");
            case 499: return Pair("Request cancelled", "The request was cancelled before completion.");
            case 500:
                if (Has(code, "DATA_LOSS")) return Pair("Data loss", "The provider reported a data integrity failure.");
                if (Has(code, "UNKNOWN")) return Pair("Unknown provider error", "The provider could not identify the cause of the failure.");
                return Pair("Internal server error", "The provider encountered an internal error.");
            case 501: return Pair("Not implemented", "The provider does not support this operation.");
            case 502: return Pair("Bad gateway", "The provider received an invalid response from an upstream service.");
            case 503: return Pair("Service unavailable", "The provider is temporarily unavailable.");
            case 504: return Pair("Deadline exceeded", "The provider did not complete the request before its deadline.");
        }

        if (Has(code, "RESOURCE_EXHAUSTED") || Has(code, "RATE_LIMIT") || Has(code, "INSUFFICIENT_QUOTA") || Has(code, "QUOTA_EXCEEDED"))
            return Pair("Resource exhausted", "The provider's rate or usage limit has been reached.");
        if (Has(code, "UNAUTHENTICATED") || Has(code, "AUTHENTICATION_ERROR"))
            return Pair("Authentication required", "Authentication credentials are missing or invalid.");
        if (Has(code, "PERMISSION_DENIED") || Has(code, "PERMISSION_ERROR"))
            return Pair("Permission denied", "The current account is not permitted to use this resource.");
        if (Has(code, "NOT_FOUND")) return Pair("Resource not found", "The requested model or endpoint could not be found.");
        if (Has(code, "FAILED_PRECONDITION")) return Pair("Failed precondition", "The request cannot be processed until its required conditions are met.");
        if (Has(code, "OUT_OF_RANGE")) return Pair("Value out of range", "A request value is outside the supported range.");
        if (Has(code, "INVALID_ARGUMENT") || Has(code, "INVALID_REQUEST_ERROR"))
            return Pair("Invalid request", "The request contains an invalid or unsupported value.");
        if (Has(code, "ALREADY_EXISTS")) return Pair("Resource already exists", "The requested resource already exists.");
        if (Has(code, "ABORTED")) return Pair("Request aborted", "The provider could not complete the request because of a conflict.");
        if (Has(code, "REQUEST_TOO_LARGE")) return Pair("Request too large", "The request exceeds the provider's size limit.");
        if (Has(code, "PROHIBITED_CONTENT") || Has(code, "CONTENT_POLICY_VIOLATION") || Has(code, "SAFETY") || Has(code, "CONTENT_FILTER"))
            return Pair("Content prohibited", "The request was blocked by the provider's content policy.");
        if (Has(code, "REQUEST_TIMEOUT")) return Pair("Request timed out", "The provider did not complete the request in time.");
        if (Has(code, "DEADLINE_EXCEEDED")) return Pair("Deadline exceeded", "The provider did not complete the request before its deadline.");
        if (Has(code, "OVERLOADED_ERROR") || Has(code, "UNAVAILABLE"))
            return Pair("Service unavailable", "The provider is temporarily unavailable.");
        if (Has(code, "NOT_IMPLEMENTED")) return Pair("Not implemented", "The provider does not support this operation.");
        if (Has(code, "DATA_LOSS")) return Pair("Data loss", "The provider reported a data integrity failure.");
        if (Has(code, "INTERNAL_SERVER_ERROR") || Has(code, "INTERNAL_ERROR"))
            return Pair("Internal server error", "The provider encountered an internal error.");
        if (Has(code, "CANCELLED")) return Pair("Request cancelled", "The request was cancelled before completion.");
        return Pair("AI request failed", "The AI provider could not complete the request.");
    }

    static (string Title, string Body) Pair(string title, string body) =>
        (Localization.T(title), Localization.T(body));
}
