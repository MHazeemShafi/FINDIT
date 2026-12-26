using FindIt.Core.Contracts;
using FindIt.Core.Models;
using Xunit;

namespace FindIt.Core.Tests;

public class BridgeProtocolTests
{
    [Fact]
    public void TryParseRequest_AcceptsValidAllowlistedCommand()
    {
        var json = """{"v":1,"id":"req-1","type":"app.handshake","payload":{"clientVersion":"0.1.0"}}""";
        bool ok = BridgeProtocol.TryParseRequest(json, out var req, out var err);

        Assert.True(ok);
        Assert.Null(err);
        Assert.NotNull(req);
        Assert.Equal("app.handshake", req!.Type);
    }

    [Fact]
    public void TryParseRequest_RejectsUnlistedFilesystemCommand()
    {
        var json = """{"v":1,"id":"req-2","type":"fs.readRawPath","payload":{"path":"C:\\Windows\\System32"}}""";
        bool ok = BridgeProtocol.TryParseRequest(json, out var req, out var err);

        Assert.False(ok);
        Assert.Null(req);
        Assert.Contains("not allowlisted", err);
    }

    [Fact]
    public void TryParseRequest_RejectsWrongProtocolVersion()
    {
        var json = """{"v":2,"id":"req-3","type":"app.handshake","payload":{}}""";
        bool ok = BridgeProtocol.TryParseRequest(json, out _, out var err);

        Assert.False(ok);
        Assert.Contains("Invalid v1", err);
    }

    [Fact]
    public void TryParseRequest_RejectsOversizedPayload()
    {
        string huge = new string('a', BridgeProtocol.MaxPayloadBytes + 100);
        var json = $"{{\"v\":1,\"id\":\"req-4\",\"type\":\"app.handshake\",\"payload\":\"{huge}\"}}";
        bool ok = BridgeProtocol.TryParseRequest(json, out _, out var err);

        Assert.False(ok);
        Assert.Contains("64 KB", err);
    }

    [Fact]
    public void AppSettings_DefaultsPreserveLockedDecisions()
    {
        var settings = new AppSettings();
        Assert.Equal(ThemePreference.System, settings.Theme);
        Assert.Equal(5, settings.FloatingQueryTtlMinutes);
        Assert.Equal("Alt + Space", settings.Hotkey.DisplayText);
        Assert.False(settings.StartWithWindows);
        Assert.True(settings.StayInTray);
    }
}
