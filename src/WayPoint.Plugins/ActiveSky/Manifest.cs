using System.Collections.Immutable;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.ActiveSky;

/// <summary>
/// Active Sky writes the weather it flies into a file of its own, one line an airport: code, METAR, forecast and winds, with
/// "::" between. Only that file is read; nothing is written, and nothing is asked of Active Sky.
/// </summary>
public sealed class ActiveSkyPlugin : IPlugin, ISimWeather
{
    /// <summary>The real one has 1.5 MB and 5,600 lines.</summary>
    private const string Snapshot = "current_wx_snapshot.txt";

    private IPluginHost? _host;

    public PluginManifest Manifest { get; } = new("activeSky", "Active Sky", PluginKind.App, "1.0.21", PluginManifest.CurrentContract, "cloud", "cyan",
        "wayPoint starts it before MSFS, so the weather is ready.")
    {
        WhenOff = "Not read and not started. Its values say so.",
        Capabilities = [Capability.InstallRead, Capability.FilesRead, Capability.ProcessWatch, Capability.ProgramStart, Capability.ProgramClose],
        Program = new("AS_FS")
        {
            Start = new(AfterSim: false, 10), Close = 30, Record = new(RecordBy.Name, "Active Sky FS"), IconIsFile = true, Files = [new(FolderRoot.Install, [])],
            Reads = [new(FolderRoot.RoamingData, ["HiFi", "AS_FS", "Weather"])], ReadsAsItStands = true, ReadsLatin1 = true,
        },
        Settings = [new("startClose", SettingKind.Info, "Started and closed by wayPoint") { Words = "see Flows", Link = "flows" }],
    };

    public void Start(IPluginHost host) => _host = host;

    public async Task<Answer<SimWeather>> ReadAsync(ImmutableList<string> airports, CancellationToken ct)
    {
        var said = await _host!.Get<IRootedFiles>().ReadAsync(Snapshot, ct);
        return said.Is(out var file) ? Answer.Of(new SimWeather(file.WrittenAt, Metars(file.Text, airports))) : Answer.CantTell<SimWeather>(said.CantTell ?? "no answer");
    }

    /// <summary>The file is written anew in place, so a read can meet half of it: a line that is not whole is passed over.</summary>
    private static ImmutableDictionary<string, string> Metars(string text, ImmutableList<string> airports)
    {
        var found = ImmutableDictionary.CreateBuilder<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var at = 0; at < text.Length && found.Count < airports.Count;)
        {
            var end = text.AsSpan(at).IndexOfAny('\r', '\n') is >= 0 and var length ? at + length : text.Length;
            var line = text.AsSpan(at, end - at);
            at = end + 1;
            if (line.Length < 8 || line.Slice(4, 2) is not "::") continue;
            var code = line[..4].ToString();
            if (!airports.Contains(code, StringComparer.OrdinalIgnoreCase)) continue;
            // Without its end the line is still being written.
            if (line[6..].IndexOf("::", StringComparison.Ordinal) is not (>= 0 and var most)) continue;
            var metar = line.Slice(6, most).ToString();
            // A line that isn't its airport's own report is skipped.
            if (metar.StartsWith(code + " ", StringComparison.OrdinalIgnoreCase)) found.TryAdd(code, metar);
        }
        return found.ToImmutable();
    }
}
