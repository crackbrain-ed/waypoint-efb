using System.Text;
using System.Text.RegularExpressions;

namespace WayPoint.Core.Pegasus;

/// <summary>
/// Reads the end of Pegasus's daily log, and only reads: the file is opened for reading with every share, kept open for
/// no longer than one read, and its lines are turned into signs at once. No line, path, number or name leaves this class.
/// </summary>
public sealed partial class PegasusLogFile(Func<string?> folder, Action<string> log) : IPegasusLog
{
    private const int MaxPerRead = 1 << 20;
    private const int MaxLine = 64 * 1024;

    [GeneratedRegex(@"^pegasus[0-9]{8}\.log\z", RegexOptions.CultureInvariant)]
    private static partial Regex Name();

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

    public PegasusRead Read(string watch)
    {
        lock (_gate)
        {
            try { return ReadLocked(watch); }
            catch (Exception e)
            {
                Failed(e);
                return PegasusRead.Unreadable;
            }
        }
    }

    private void Failed(Exception e)
    {
        if (!_logged) log($"The Pegasus log was not read: {e.GetType().Name}");
        _logged = true;
    }

    private PegasusRead ReadLocked(string watch)
    {
        var dir = folder();
        var newest = Newest(dir, out var listed);
        if (!listed)
        {
            _first = true;
            return PegasusRead.Unreadable;
        }
        // Another folder holds other history: it is taken up at its end, like the first look.
        if (_first || watch != _watch || !string.Equals(dir, _folderRead, StringComparison.Ordinal))
        {
            (_watch, _first, _folderRead) = (watch, false, dir);
            Reset(newest, newest is null ? 0 : Length(newest));
            _logged = false;
            return PegasusRead.Nothing;
        }
        List<PegasusSign> signs = [];
        var budget = MaxPerRead;
        var readable = true;
        // Only a later day's name rolls over: an older file left behind when today's goes is history.
        if (newest is not null && _file is not null && string.CompareOrdinal(Path.GetFileName(newest), Path.GetFileName(_file)) > 0)
        {
            // A new day: the old file is finished first, then the new one is read from its start.
            var finished = Drain(_file, signs, ref budget);
            readable &= finished;
            // Move on only when the old file was read to its end.
            if (finished && budget > 0) Reset(newest, 0);
        }
        else if (newest is not null && _file is null) Reset(newest, 0);
        if (_file is not null) readable &= Drain(_file, signs, ref budget);
        // A file that stays unreadable is said once.
        if (readable) _logged = false;
        return new(readable, signs);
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
            var names = Directory.EnumerateFiles(dir, "pegasus*.log").Select(Path.GetFileName).Where(n => n is not null && Name().IsMatch(n))
                .OrderBy(n => n, StringComparer.Ordinal).ToList();
            listed = true;
            return names.Count == 0 ? null : Path.Combine(dir, names[^1]!);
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

    private bool Drain(string path, List<PegasusSign> signs, ref int budget)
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
                for (var i = 0; i < n; i++) Take(buffer[i], signs);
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

    private void Take(byte b, List<PegasusSign> signs)
    {
        if (b == (byte)'\n')
        {
            if (!_dropping && Sign(_partial) is { } sign) signs.Add(sign);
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

    private static PegasusSign? Sign(List<byte> line) => PegasusLines.Sign(Encoding.UTF8.GetString(line.ToArray()).TrimEnd('\r'));
}
