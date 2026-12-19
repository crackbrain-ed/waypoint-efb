using System.Text.Json;

namespace WayPoint.Core.Plans;

public abstract record Any2GsxRead
{
    public sealed record Answer(string State, string Phase, long OfpId) : Any2GsxRead;
    public sealed record Silent(string Why) : Any2GsxRead;

    internal static Any2GsxRead From(JsonElement root)
    {
        string Text(string name) => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
        long ofp = 0;
        if (root.TryGetProperty("ofpId", out var id))
        {
            if (id.ValueKind == JsonValueKind.Number) id.TryGetInt64(out ofp);
            else if (id.ValueKind == JsonValueKind.String) long.TryParse(id.GetString(), out ofp);
        }
        return new Answer(Text("state"), Text("phase"), ofp);
    }
}

/// <summary>Any2GSX's status, read and nothing else.</summary>
public interface IAny2GsxStatus
{
    Task<Any2GsxRead> ReadAsync(int port, CancellationToken ct);
}

public sealed class HttpAny2GsxStatus(HttpClient http) : IAny2GsxStatus
{
    public async Task<Any2GsxRead> ReadAsync(int port, CancellationToken ct)
    {
        if (port is <= 0 or > 65535) return new Any2GsxRead.Silent("no port");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(3));
        try
        {
            using var doc = JsonDocument.Parse(await http.GetStringAsync($"http://localhost:{port}/v1/status", limit.Token));
            return doc.RootElement.ValueKind == JsonValueKind.Object ? Any2GsxRead.From(doc.RootElement) : new Any2GsxRead.Silent("not a status");
        }
        catch (Exception e) when (e is HttpRequestException or IOException or JsonException || (e is OperationCanceledException && !ct.IsCancellationRequested))
        {
            return new Any2GsxRead.Silent(e.GetType().Name);
        }
    }
}

/// <summary>Invented statuses on a timeline of replay seconds: {t, state, phase, ofpId} per line.</summary>
public sealed class FixtureAny2GsxStatus(string timelinePath, Func<TimeSpan> replayElapsed) : IAny2GsxStatus
{
    public Task<Any2GsxRead> ReadAsync(int port, CancellationToken ct)
    {
        try
        {
            Any2GsxRead latest = new Any2GsxRead.Silent("not started");
            var elapsed = replayElapsed().TotalSeconds;
            foreach (var line in File.ReadLines(timelinePath).Where(l => !string.IsNullOrWhiteSpace(l)))
            {
                using var doc = JsonDocument.Parse(line);
                if (doc.RootElement.GetProperty("t").GetDouble() > elapsed) break;
                latest = Any2GsxRead.From(doc.RootElement);
            }
            return Task.FromResult(latest);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException)
        {
            return Task.FromResult<Any2GsxRead>(new Any2GsxRead.Silent(e.GetType().Name));
        }
    }
}
