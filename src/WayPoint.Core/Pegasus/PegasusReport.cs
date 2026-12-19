using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace WayPoint.Core.Pegasus;

/// <summary>What Pegasus holds since it last started. Only this leaves the reader.</summary>
/// <remarks>SendUnproven: the report was being sent, and no line shows that it went through.</remarks>
public enum PegasusVerdict { NoFlight, SendUnproven, NotReported, CantTell }

public interface IPegasusReport
{
    /// <summary>Never throws.</summary>
    PegasusVerdict Read();
}

/// <summary>Walks lines from the newest back to the first one that says whether a flight is still held.</summary>
internal sealed class ReportWalk
{
    private bool _phaseSince;

    /// <summary>The verdict once <paramref name="line"/> decides it, else null.</summary>
    public PegasusVerdict? Take(string line)
    {
        PegasusVerdict found;
        if (PegasusLines.Started(line)) found = PegasusVerdict.NoFlight;
        else
        {
            switch (PegasusLines.Sign(line))
            {
                case PegasusSign.TrackingStarted: return PegasusVerdict.NotReported;
                case PegasusSign.ReportSending: found = PegasusVerdict.SendUnproven; break;
                case PegasusSign.OnGround or PegasusSign.Flying: _phaseSince = true; return null;
                default: return null;
            }
        }
        // A flight seen after that with no tracking line: something was missed.
        return _phaseSince ? PegasusVerdict.CantTell : found;
    }
}

/// <summary>
/// Reads Pegasus's daily logs backwards, newest first, and only reads them. No line, path, number or name leaves this
/// class.
/// </summary>
public sealed partial class PegasusReportFile(Func<string?> folder, Action<string> log) : IPegasusReport
{
    private const int MaxFiles = 14;
    private const int MaxBytes = 8 << 20;

    [GeneratedRegex(@"^pegasus[0-9]{8}\.log\z", RegexOptions.CultureInvariant)]
    private static partial Regex Name();

    private bool _logged;

    public PegasusVerdict Read()
    {
        try
        {
            var verdict = Walk();
            _logged = false;
            return verdict;
        }
        catch (Exception e)
        {
            if (!_logged) log($"The Pegasus log was not read: {e.GetType().Name}");
            _logged = true;
            return PegasusVerdict.CantTell;
        }
    }

    private PegasusVerdict Walk()
    {
        if (folder() is not { Length: > 0 } dir || !Directory.Exists(dir)) return PegasusVerdict.CantTell;
        var files = Directory.EnumerateFiles(dir, "pegasus*.log").Where(f => Name().IsMatch(Path.GetFileName(f)))
            .OrderByDescending(Path.GetFileName, StringComparer.Ordinal).Take(MaxFiles);
        var walk = new ReportWalk();
        var budget = MaxBytes;
        foreach (var file in files)
        {
            var (lines, whole) = Tail(file, ref budget);
            for (var i = lines.Length - 1; i >= 0; i--)
                if (walk.Take(lines[i]) is { } verdict) return verdict;
            // An older file says nothing while part of a newer one is still unread.
            if (!whole) break;
        }
        return PegasusVerdict.CantTell;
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

/// <summary>For a replay: the script's lines up to the replay's own time.</summary>
public sealed class FixturePegasusReport(string path, Func<TimeSpan> elapsed) : IPegasusReport
{
    private sealed record Entry(double At, string? Line, string? On = null);

    public PegasusVerdict Read()
    {
        try
        {
            var now = elapsed().TotalSeconds;
            var written = File.ReadLines(path).Where(l => !string.IsNullOrWhiteSpace(l))
                .Select(l => JsonSerializer.Deserialize<Entry>(l, new JsonSerializerOptions(JsonSerializerDefaults.Web)))
                .Where(e => e is { Line: not null, On: null } && e.At <= now).Select(e => e!.Line!).ToList();
            var walk = new ReportWalk();
            for (var i = written.Count - 1; i >= 0; i--)
                if (walk.Take(written[i]) is { } verdict) return verdict;
            return PegasusVerdict.CantTell;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return PegasusVerdict.CantTell;
        }
    }
}
