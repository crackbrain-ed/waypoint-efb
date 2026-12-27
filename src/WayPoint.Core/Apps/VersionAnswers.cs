using System.Collections.Immutable;
using System.Text.Json;

namespace WayPoint.Core.Apps;

/// <summary>
/// The pilot's two answers to a newer version, by the app's id: "Not now" and "Not this version". Both hold over a restart. A file
/// that can't be understood counts as empty and is written anew with the next answer. The log says neither an app nor a version.
/// </summary>
public sealed class VersionAnswers(string folder, Action<string> log)
{
    public const string FileName = "app-versions-told.json";
    private const int MaxBytes = 64 * 1024;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed record Held(ImmutableDictionary<string, string> Later, ImmutableDictionary<string, string> Skip)
    {
        public static Held Nothing { get; } = new(ImmutableDictionary<string, string>.Empty, ImmutableDictionary<string, string>.Empty);
    }

    private readonly object _gate = new();
    private Held? _held;

    private string Path_ => Path.Combine(folder, FileName);

    /// <summary>The version the pilot said "Not now" to; null for none.</summary>
    public string? Later(string id) => Kept().Later.GetValueOrDefault(id);

    /// <summary>The version the pilot wants to hear nothing of; null for none.</summary>
    public string? LeftOut(string id) => Kept().Skip.GetValueOrDefault(id);

    public void SayLater(IEnumerable<KeyValuePair<string, string>> versions) => Change(h => h with { Later = h.Later.SetItems(versions) });

    public void Leave(string id, string version) => Change(h => h with { Skip = h.Skip.SetItem(id, version) });

    // The first use reads it: that is after the first reading of a version, so no start waits for it.
    private Held Kept()
    {
        lock (_gate) return _held ??= Read();
    }

    private Held Read()
    {
        try
        {
            var file = new FileInfo(Path_);
            if (!file.Exists) return Held.Nothing;
            if (file.Length <= MaxBytes && JsonSerializer.Deserialize<Held>(File.ReadAllText(Path_), Json) is { Later: { } later, Skip: { } skip }
                && !later.Values.Concat(skip.Values).Contains(null!)) return new(later, skip);
            log("App versions: your answers were not understood and begin anew.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { log($"App versions: your answers could not be read ({e.GetType().Name})."); }
        return Held.Nothing;
    }

    private void Change(Func<Held, Held> to)
    {
        lock (_gate)
        {
            _held = to(Kept());
            // Not written, it holds for this run.
            try
            {
                Directory.CreateDirectory(folder);
                File.WriteAllText(Path_ + ".tmp", JsonSerializer.Serialize(_held, Json));
                File.Move(Path_ + ".tmp", Path_, true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { log($"App versions: your answer was not kept ({e.GetType().Name})."); }
        }
    }
}
