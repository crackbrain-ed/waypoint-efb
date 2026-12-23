using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.RealWorld;

/// <summary>
/// The sources of a fake run: invented answers in a folder with the plugin's id, each in the file its question names, or in the
/// "none.json" beside it. Nothing reaches the network. A key that starts "invalid-" is refused.
/// </summary>
public sealed class SavedAnswers(string folder, TimeProvider? clock = null) : IRealAsk
{
    public bool Invented => true;

    public Task<RealRead<string>> AskAsync(PluginManifest plugin, OutsideQuestion question, SecretKey? key, string what, CancellationToken ct)
    {
        static Task<RealRead<string>> No(RealReason why) => Task.FromResult<RealRead<string>>(new RealRead<string>.NoAnswer(why));
        if (question.WithKey && key is null) return No(RealReason.NoKey);
        if (question.WithKey && key!.Value.StartsWith("invalid-", StringComparison.Ordinal)) return No(RealReason.BadKey);
        if (question.Saved?.Replace('/', '\\') is not { } saved || !ManifestCheck.IsOwnPath(saved)) return No(RealReason.BadAnswer);
        var file = Path.Combine(folder, plugin.Id, saved + ".json");
        return (Read(file) ?? Read(Path.Combine(Path.GetDirectoryName(file)!, "none.json"))) is { } text
            ? Task.FromResult<RealRead<string>>(new RealRead<string>.Got(text, (clock ?? TimeProvider.System).GetUtcNow())) : No(RealReason.BadAnswer);
    }

    private static string? Read(string file)
    {
        try { return File.ReadAllText(file); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }
}
