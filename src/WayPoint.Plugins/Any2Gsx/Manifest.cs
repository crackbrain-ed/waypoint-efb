using System.Globalization;
using System.Text.Json;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.Any2Gsx;

public sealed class Any2GsxPlugin : IPlugin, ILoadingStatus
{
    /// <summary>The one path that is read. Nothing is ever sent to the program.</summary>
    private const string Status = "/v1/status";

    private IPluginHost? _host;

    public PluginManifest Manifest { get; } = new("any2gsx", "Any2GSX", PluginKind.App, "1.0.21", PluginManifest.CurrentContract, "fuel", "copper",
        "The loading phase, and which plan it holds.")
    {
        WhenOff = "Not read and not started. Its values say so.",
        Capabilities = [Capability.SimRead, Capability.LoopbackGet, Capability.InstallRead, Capability.ProgramClose],
        Program = new("Any2GSX") { Close = 10, Folder = new(FolderRoot.RoamingData, ["Any2GSX"]), Files = [new(FolderRoot.RoamingData, ["Any2GSX", "bin"])] },
        Variables = [new("port", "L:ANY2GSX_API_PORT", "number", 0, 65535) { FixtureField = "any2gsxPort" }],
        Loopback = new("port", [Status]),
    };

    public void Start(IPluginHost host) => _host = host;

    public async Task<Answer<LoadingStatus>> ReadAsync(CancellationToken ct)
    {
        var said = await _host!.Get<ILoopbackReader>().GetAsync(Status, ct);
        if (!said.Is(out var text)) return Answer.CantTell<LoadingStatus>(said.CantTell ?? "no answer");
        try
        {
            using var doc = JsonDocument.Parse(text);
            if (doc.RootElement is { ValueKind: JsonValueKind.Object } root && Plan(root) is { } plan)
            {
                var word = root.TryGetProperty("phase", out var phase) && phase.ValueKind == JsonValueKind.String ? phase.GetString()! : "";
                return Answer.Of(new LoadingStatus(word, plan == 0 ? null : plan.ToString(CultureInfo.InvariantCulture)) { Preparing = word == "Preparation" });
            }
        }
        // The second: a text in it that is not whole.
        catch (Exception e) when (e is JsonException or InvalidOperationException) { }
        return Answer.CantTell<LoadingStatus>("not a status");
    }

    /// <summary>SimBrief's number of the plan it holds; 0 when it holds none, null when what stands there is no number.</summary>
    private static long? Plan(JsonElement root) => !root.TryGetProperty("ofpId", out var id) ? 0 : id.ValueKind switch
    {
        JsonValueKind.Null => 0,
        JsonValueKind.Number when id.TryGetInt64(out var number) => number,
        JsonValueKind.String when id.GetString() is { } text => text.Length == 0 ? 0
            : long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number) ? number : null,
        _ => null,
    };
}
