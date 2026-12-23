using System.Text.Json;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Tests.Plugins;

/// <summary>An invented program that loads the aircraft, as a plugin's author would write it: this file and its line in the list add it.</summary>
public sealed class ExampleTool : IPlugin, ILoadingStatus
{
    private const string Status = "/status";

    private IPluginHost? _host;

    public PluginManifest Manifest { get; } = new("exampletool", "Example Tool", PluginKind.App, "1.0.0", PluginManifest.CurrentContract, "truck", "sand",
        "The loading phase of an invented program.")
    {
        Capabilities = [Capability.SimRead, Capability.LoopbackGet, Capability.InstallRead, Capability.ProgramClose],
        Program = new("ExampleLoader") { Folder = new(FolderRoot.RoamingData, ["ExampleLoader"]), Close = 15 },
        Variables = [new("port", "L:EXAMPLE_TOOL_PORT", "number", 0, 65535)],
        Loopback = new("port", [Status]),
        Settings = [new("crew", SettingKind.Number, "Loaders") { Saved = "exampletoolCrew", Min = 1, Max = 9, Help = "How many load the aircraft." }],
    };

    public void Start(IPluginHost host) => _host = host;

    public async Task<Answer<LoadingStatus>> ReadAsync(CancellationToken ct)
    {
        var said = await _host!.Get<ILoopbackReader>().GetAsync(Status, ct);
        if (!said.Is(out var text)) return said.As<LoadingStatus>();
        try
        {
            using var doc = JsonDocument.Parse(text);
            return Answer.Of(new LoadingStatus(doc.RootElement.GetProperty("doing").GetString() ?? "", null));
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException) { return Answer.CantTell<LoadingStatus>("not a status"); }
    }
}
