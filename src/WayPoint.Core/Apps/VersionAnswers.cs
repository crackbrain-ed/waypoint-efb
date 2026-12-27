using System.Collections.Immutable;
using System.Text.Json;

namespace WayPoint.Core.Apps;

/// <summary>
/// The pilot's two answers to a newer version, by the app's id: "Not now" and "Not this version". "Not now" holds until the
/// next start and is never written. "Not this version" is kept in a file. One that can't be understood counts as empty and is written
/// anew with the next answer. One that can't be read now is left alone and read again later; the answers given meanwhile are put to it
/// then. The log says neither an app nor a version.
/// </summary>
public sealed class VersionAnswers(string folder, Action<string> log)
{
    public const string FileName = "app-versions-told.json";
    private const int MaxBytes = 64 * 1024;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>What the file holds.</summary>
    private sealed record Held(ImmutableDictionary<string, string> Skip);

    private static readonly ImmutableDictionary<string, string> None = ImmutableDictionary<string, string>.Empty;
    private readonly object _gate = new();
    private volatile ImmutableDictionary<string, string> _later = None;
    private ImmutableDictionary<string, string>? _skip;
    private bool _unread;
    /// <summary>Given while the file could not be read.</summary>
    private ImmutableDictionary<string, string> _since = None;

    private string Path_ => Path.Combine(folder, FileName);

    /// <summary>The version the pilot said "Not now" to since the start; null for none.</summary>
    public string? Later(string id) => _later.GetValueOrDefault(id);

    /// <summary>The version the pilot wants to hear nothing of; null for none.</summary>
    public string? LeftOut(string id) => Kept().GetValueOrDefault(id);

    public void SayLater(IEnumerable<KeyValuePair<string, string>> versions)
    {
        lock (_gate) _later = _later.SetItems(versions);
    }

    public void Leave(string id, string version)
    {
        lock (_gate)
        {
            Reload();
            _skip = Kept().SetItem(id, version);
            if (_unread) _since = _since.SetItem(id, version);
            else Write();
        }
    }

    /// <summary>The app was forgotten, or is compared with another project now: what the pilot said to its versions says nothing any more.</summary>
    public void Drop(string id)
    {
        lock (_gate)
        {
            Reload();
            (_later, _since) = (_later.Remove(id), _since.Remove(id));
            if (!Kept().ContainsKey(id)) return;
            _skip = _skip!.Remove(id);
            if (!_unread) Write();
        }
    }

    // The first use reads it: that is after the first reading of a version, so no start waits for it.
    private ImmutableDictionary<string, string> Kept()
    {
        lock (_gate)
        {
            if (_skip is null) Load();
            return _skip!;
        }
    }

    /// <summary>The file could not be read yet.</summary>
    public bool Unread
    {
        get { lock (_gate) return _unread; }
    }

    /// <summary>Tries the file again if it could not be read yet.</summary>
    public void Reload()
    {
        lock (_gate)
            if (_unread) Load();
    }

    private void Load()
    {
        if (Read() is not { } read)
        {
            (_skip, _unread) = (_skip ?? None, true);
            return;
        }
        (_skip, _unread) = (read.SetItems(_since), false);
        if (_since.IsEmpty) return;
        _since = None;
        Write();
    }

    /// <summary>Null when it can't be read now.</summary>
    private ImmutableDictionary<string, string>? Read()
    {
        try
        {
            var file = new FileInfo(Path_);
            if (!file.Exists) return None;
            if (file.Length <= MaxBytes && JsonSerializer.Deserialize<Held>(File.ReadAllText(Path_), Json) is { Skip: { } skip }
                && !skip.Values.Contains(null!)) return skip;
            log("App versions: your answers were not understood and begin anew.");
        }
        catch (JsonException) { log("App versions: your answers were not understood and begin anew."); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (!_unread) log($"App versions: your answers could not be read ({e.GetType().Name}).");
            return null;
        }
        return None;
    }

    private void Write()
    {
        // Not written, it holds for this run.
        try
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path_ + ".tmp", JsonSerializer.Serialize(new Held(_skip!), Json));
            File.Move(Path_ + ".tmp", Path_, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { log($"App versions: your answer was not kept ({e.GetType().Name})."); }
    }
}
