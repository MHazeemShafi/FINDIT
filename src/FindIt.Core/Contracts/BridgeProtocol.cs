using System.Text.Json;

namespace FindIt.Core.Contracts;

public static class BridgeProtocol
{
    public const int Version = 1;
    public const int MaxPayloadBytes = 64 * 1024;

    public static readonly IReadOnlySet<string> AllowlistedCommands = new HashSet<string>(StringComparer.Ordinal)
    {
        "app.handshake",
        "settings.get",
        "settings.update",
        "hotkey.test",
        "hotkey.reset",
        "window.hideFloating",
        "window.openMain",
        "window.resizeFloating",
        "floating.queryState",
        "perf.focused",
        "ui.ready",
        "home.stats",
        "locations.list",
        "locations.pickFolder",
        "locations.add",
        "locations.remove",
        "locations.pause",
        "locations.resume",
        "locations.rescan",
        "locations.rebuild",
        "files.query",
        "indexing.status",
        "indexing.pause",
        "indexing.resume",
        "indexing.cancel",
        "indexing.events",
        "file.open",
        "file.openFolder",
        "file.copyPath",
        "file.showProperties",
        "search.query",
        "search.cancel",
        "preview.load",
        "favorite.toggle",
        "favorite.list",
        "favorite.clear",
        "history.list",
        "history.record",
        "history.remove",
        "history.clear",
        "onboarding.commonFolders",
        "onboarding.complete",
        "indexing.retryFailed",
        "indexing.clearCompleted",
        "indexing.jobs",
        "storage.info",
        "storage.verify",
        "storage.resetIndex",
        "storage.resetAll",
        "diagnostics.export",
        "app.openExternal"
    };

    public static bool TryParseRequest(string json, out BridgeRequest? request, out string? errorMessage)
    {
        request = null;
        errorMessage = null;

        if (string.IsNullOrWhiteSpace(json))
        {
            errorMessage = "Empty bridge message.";
            return false;
        }

        if (System.Text.Encoding.UTF8.GetByteCount(json) > MaxPayloadBytes)
        {
            errorMessage = "Payload exceeds 64 KB limit.";
            return false;
        }

        try
        {
            var parsed = JsonSerializer.Deserialize<BridgeRequest>(json, BridgeJsonOptions.Default);
            if (parsed is null || parsed.V != Version || string.IsNullOrWhiteSpace(parsed.Id) || string.IsNullOrWhiteSpace(parsed.Type))
            {
                errorMessage = "Invalid v1 bridge envelope.";
                return false;
            }

            if (!AllowlistedCommands.Contains(parsed.Type))
            {
                errorMessage = $"Command '{parsed.Type}' is not allowlisted.";
                return false;
            }

            request = parsed;
            return true;
        }
        catch (JsonException)
        {
            errorMessage = "Malformed JSON bridge message.";
            return false;
        }
    }
}

public static class BridgeJsonOptions
{
    public static readonly JsonSerializerOptions Default = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };
}

public sealed record BridgeRequest(
    int V,
    string Id,
    string Type,
    JsonElement? Payload
);

public sealed record BridgeError(string Code, string Message);

public sealed record BridgeResponse(
    int V,
    string Id,
    bool Ok,
    object? Data = null,
    BridgeError? Error = null
)
{
    public static BridgeResponse Success(string id, object? data = null) =>
        new(BridgeProtocol.Version, id, true, data, null);

    public static BridgeResponse Fail(string id, string code, string message) =>
        new(BridgeProtocol.Version, id, false, null, new BridgeError(code, message));
}

public sealed record BridgeEvent(
    int V,
    string Event,
    object? Payload
)
{
    public static BridgeEvent Create(string eventName, object? payload = null) =>
        new(BridgeProtocol.Version, eventName, payload);
}
