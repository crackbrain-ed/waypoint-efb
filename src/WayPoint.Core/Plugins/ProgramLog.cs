using System.Collections.Immutable;
using System.Text;
using System.Text.Json;

namespace WayPoint.Core.Plugins;

/// <param name="Readable">False while the log can't be listed or read.</param>
public sealed record LogLines(bool Readable, ImmutableList<string> Lines)
{
    public static LogLines Unreadable { get; } = new(false, []);
    public static LogLines Nothing { get; } = new(true, []);

    /// <summary>The lines are in no log, view or exception.</summary>
    public override string ToString() => nameof(LogLines);
}

/// <summary>The log a program writes, only read.</summary>
public interface IProgramLog
{
    /// <summary>
    /// The lines written since the last call. A new <paramref name="watch"/> (the flight id) starts at the end of the log, so
    /// lines from before the flight never count. Never throws.
    /// </summary>
    LogLines Since(string watch);

    /// <summary>
    /// Hands over the lines from the newest back until <paramref name="found"/> says that it has what it looks for. False when
    /// it never did; null when the log could not be read. It throws only what <paramref name="found"/> throws, and on a cancel.
    /// </summary>
    bool? Back(Func<string, bool> found, CancellationToken ct = default);
}

/// <summary>
/// Reads a program's daily logs, and only reads: a file is opened for reading with every share and kept open for no longer
/// than one read. No path, name or line goes into wayPoint's log.
/// </summary>
/// <param name="named">What the files' names begin with; the day and ".log" follow.</param>
/// <param name="program">What wayPoint's log calls the program.</param>
/// <param name="folder">Asked at each read; null while it is not known.</param>
public sealed class DailyLogFiles(string named, string program, Func<string?> folder, Action<string> log) : IProgramLog
{
    private const int MaxPerRead = 1 << 20;
    private const int MaxLine = 64 * 1024;
    private const int MaxFilesBack = 14;
    private const int MaxBytesBack = 8 << 20;
    private const string End = ".log";

    private readonly object _gate = new();
    private string? _watch;
    private string? _file;
    private string? _folderRead;
    private long _position;
    private readonly List<byte> _partial = [];
    private bool _dropping;
    /// <summary>The next listing that works is a first look, which starts at the end.</summary>
    private bool _first = true;
    private bool _logged;
    private volatile bool _loggedBack;

    private bool IsDaily(string? name) => name?.Length == named.Length + 8 + End.Length && name.StartsWith(named, StringComparison.Ordinal)
        && name.EndsWith(End, StringComparison.Ordinal) && name.AsSpan(named.Length, 8).IndexOfAnyExceptInRange('0', '9') < 0;

    /// <summary>The daily files, the newest first.</summary>
    private List<string> Daily(string dir) => Directory.EnumerateFiles(dir, $"{named}*{End}").Where(f => IsDaily(Path.GetFileName(f)))
        .OrderByDescending(Path.GetFileName, StringComparer.Ordinal).ToList();

    private void Unread(Exception e) => log($"The {program} log was not read: {e.GetType().Name}");

    public LogLines Since(string watch)
    {
        lock (_gate)
        {
            try { return SinceLocked(watch); }
            catch (Exception e)
            {
                Failed(e);
                return LogLines.Unreadable;
            }
        }
    }

    private void Failed(Exception e)
    {
        if (!_logged) Unread(e);
        _logged = true;
    }

    private LogLines SinceLocked(string watch)
    {
        var dir = folder();
        var newest = Newest(dir, out var listed);
        if (!listed)
        {
            _first = true;
            return LogLines.Unreadable;
        }
        // Another folder holds other history: it is taken up at its end, like the first look.
        if (_first || watch != _watch || !string.Equals(dir, _folderRead, StringComparison.Ordinal))
        {
            (_watch, _first, _folderRead) = (watch, false, dir);
            Reset(newest, newest is null ? 0 : Length(newest));
            _logged = false;
            return LogLines.Nothing;
        }
        var lines = ImmutableList.CreateBuilder<string>();
        var budget = MaxPerRead;
        var readable = true;
        // Only a later day's name rolls over: an older file left behind when today's goes is history.
        if (newest is not null && _file is not null && string.CompareOrdinal(Path.GetFileName(newest), Path.GetFileName(_file)) > 0)
        {
            // A new day: the old file is finished first, then the new one is read from its start.
            var finished = Drain(_file, lines, ref budget);
            readable &= finished;
            // Move on only when the old file was read to its end.
            if (finished && budget > 0) Reset(newest, 0);
        }
        else if (newest is not null && _file is null) Reset(newest, 0);
        if (_file is not null) readable &= Drain(_file, lines, ref budget);
        // A file that stays unreadable is said once.
        if (readable) _logged = false;
        return new(readable, lines.ToImmutable());
    }

    private void Reset(string? file, long position)
    {
        (_file, _position, _dropping) = (file, position, false);
        _partial.Clear();
    }

    /// <summary>The newest daily file. Listed is false when the folder can't be listed.</summary>
    private string? Newest(string? from, out bool listed)
    {
        listed = false;
        try
        {
            if (from is not { Length: > 0 } dir || !Directory.Exists(dir)) return null;
            var newest = Daily(dir).FirstOrDefault();
            listed = true;
            return newest;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Failed(e);
            return null;
        }
    }

    private static long Length(string path)
    {
        try { return new FileInfo(path).Length; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return 0; }
    }

    private bool Drain(string path, ImmutableList<string>.Builder lines, ref int budget)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length < _position)
            {
                (_position, _dropping) = (0, false);
                _partial.Clear();
            }
            stream.Seek(_position, SeekOrigin.Begin);
            var buffer = new byte[Math.Min(budget, 64 * 1024)];
            while (budget > 0)
            {
                var n = stream.Read(buffer, 0, Math.Min(buffer.Length, budget));
                if (n <= 0) break;
                budget -= n;
                _position += n;
                for (var i = 0; i < n; i++) Take(buffer[i], lines);
            }
            return true;
        }
        catch (FileNotFoundException) { return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Failed(e);
            return false;
        }
    }

    private void Take(byte b, ImmutableList<string>.Builder lines)
    {
        if (b == (byte)'\n')
        {
            if (!_dropping) lines.Add(Encoding.UTF8.GetString(_partial.ToArray()).TrimEnd('\r'));
            _partial.Clear();
            _dropping = false;
            return;
        }
        if (_dropping) return;
        _partial.Add(b);
        if (_partial.Count > MaxLine)
        {
            _partial.Clear();
            _dropping = true;
        }
    }

    public bool? Back(Func<string, bool> found, CancellationToken ct = default)
    {
        List<string> files;
        try
        {
            if (folder() is not { Length: > 0 } dir || !Directory.Exists(dir)) return null;
            files = Daily(dir);
        }
        catch (Exception e) { return NotBack(e); }
        var budget = MaxBytesBack;
        foreach (var file in files.Take(MaxFilesBack))
        {
            ct.ThrowIfCancellationRequested();
            string[] lines;
            bool whole;
            try { (lines, whole) = Tail(file, ref budget); }
            catch (Exception e) { return NotBack(e); }
            for (var i = lines.Length - 1; i >= 0; i--)
                if (found(lines[i])) return Looked(true);
            // An older file says nothing while part of a newer one is still unread.
            if (!whole) break;
        }
        return Looked(false);
    }

    private bool Looked(bool found)
    {
        _loggedBack = false;
        return found;
    }

    private bool? NotBack(Exception e)
    {
        if (!_loggedBack) Unread(e);
        _loggedBack = true;
        return null;
    }

    /// <summary>The complete lines at the end of a file, as far back as the budget goes.</summary>
    private static (string[] Lines, bool Whole) Tail(string path, ref int budget)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var length = stream.Length;
        var take = (int)Math.Min(length, budget);
        stream.Seek(length - take, SeekOrigin.Begin);
        var buffer = new byte[take];
        stream.ReadExactly(buffer);
        budget -= take;
        var whole = take == length;
        var lines = Encoding.UTF8.GetString(buffer).Split('\n');
        // The last part has no end yet; the first may begin in the middle of a line.
        var from = whole ? 0 : 1;
        return (lines.Length - 1 <= from ? [] : lines[from..^1].Select(l => l.TrimEnd('\r')).ToArray(), whole);
    }
}

/// <summary>For a replay: lines written by a script, on the replay's own clock.</summary>
public sealed class FixtureProgramLog(string path, Func<TimeSpan> elapsed) : IProgramLog
{
    private readonly object _gate = new();
    private string? _watch;
    private double _cursor;

    /// <summary>A line with "on" is written by a press, which this log never sees.</summary>
    private sealed record Entry(double At, string? Line, string? On = null);

    private IEnumerable<(double At, string Line)> Written() => File.ReadLines(path).Where(l => !string.IsNullOrWhiteSpace(l))
        .Select(l => JsonSerializer.Deserialize<Entry>(l, new JsonSerializerOptions(JsonSerializerDefaults.Web)))
        .Where(e => e is { Line: not null, On: null }).Select(e => (e!.At, e.Line!));

    public LogLines Since(string watch)
    {
        lock (_gate)
        {
            try
            {
                var now = elapsed().TotalSeconds;
                if (watch != _watch)
                {
                    (_watch, _cursor) = (watch, now);
                    return LogLines.Nothing;
                }
                var from = _cursor;
                _cursor = Math.Max(_cursor, now);
                return new(true, [.. Written().Where(w => w.At > from && w.At <= now).Select(w => w.Line)]);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
            {
                return LogLines.Unreadable;
            }
        }
    }

    public bool? Back(Func<string, bool> found, CancellationToken ct = default)
    {
        List<string> lines;
        try
        {
            var now = elapsed().TotalSeconds;
            lines = Written().Where(w => w.At <= now).Select(w => w.Line).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
        lines.Reverse();
        return lines.Any(found);
    }
}
