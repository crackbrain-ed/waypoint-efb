using System.Text;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Sim;

namespace WayPoint.Core.Plugins;

/// <summary>Where the <c>loopback.get</c> of each plugin comes from.</summary>
public interface ILoopback
{
    /// <summary>The latest sample: the ports are read from it and from nowhere else. Null when the sim says nothing.</summary>
    void Take(SimSample? sample);

    ILoopbackReader For(PluginManifest plugin);
}

/// <summary>
/// GET, on localhost, at the declared path, on the port in the plugin's own variable. A plugin can't name a host, a port or a
/// method. wayPoint itself is never asked. Whatever goes wrong is "can't tell".
/// </summary>
/// <param name="http">Of <see cref="ClientOf"/>: it follows no redirect, keeps no cookie and uses no proxy.</param>
public sealed class LocalLoopback(HttpClient http) : ILoopback
{
    public const int MostBytes = 256 * 1024;
    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(3);

    private volatile SimSample? _sample;

    /// <summary>The ports wayPoint's own servers are really bound to, for this PC and for the phone; null while they are not known. Then nothing is asked.</summary>
    public Func<IReadOnlyCollection<int>?> OwnPorts { get; set; } = () => null;

    public static HttpClient ClientOf(Outside.OutsideCalls calls) => calls.Client(redirects: false, cookies: false, proxy: false);

    public void Take(SimSample? sample) => _sample = sample;

    public ILoopbackReader For(PluginManifest plugin) => new Reader(this, plugin);

    private sealed class Reader(LocalLoopback of, PluginManifest plugin) : ILoopbackReader
    {
        public Task<Answer<string>> GetAsync(string path, CancellationToken ct) => of.GetAsync(plugin, path, ct);
    }

    private async Task<Answer<string>> GetAsync(PluginManifest plugin, string path, CancellationToken ct)
    {
        static Answer<string> No(string why) => Answer.CantTell<string>(why);
        if (plugin.Loopback is not { } declared || !declared.Paths.Contains(path)) return No("not a declared path");
        if (_sample?.Whole($"{plugin.Id}.{declared.Port}") is not (>= 1 and <= 65535 and var port)) return No("no port");
        if (OwnPorts() is not { } own) return No("wayPoint's own port is not known");
        if (own.Contains(port)) return No("wayPoint's own port");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(Limit);
        try
        {
            using var response = await http.GetAsync($"http://localhost:{port}{path}", HttpCompletionOption.ResponseHeadersRead, limit.Token);
            if (response.StatusCode != System.Net.HttpStatusCode.OK) return No($"status {(int)response.StatusCode}");
            using var body = await response.Content.ReadAsStreamAsync(limit.Token);
            using var held = new MemoryStream();
            var buffer = new byte[16384];
            for (int read; (read = await body.ReadAsync(buffer, limit.Token)) > 0;)
            {
                if (held.Length + read > MostBytes) return No("too long");
                held.Write(buffer, 0, read);
            }
            held.Position = 0;
            using var text = new StreamReader(held, Encoding.UTF8);
            return Answer.Of(text.ReadToEnd());
        }
        catch (Exception e) when (e is HttpRequestException or IOException || (e is OperationCanceledException && !ct.IsCancellationRequested))
        {
            return No(e.GetType().Name);
        }
    }
}

/// <summary>
/// Invented answers on a timeline of replay seconds, in the folder with the plugin's id: a line {t, ...} is the answer from
/// that second on. Nothing is asked of this PC, so there is no port to it.
/// </summary>
public sealed class FixtureLoopback(string folder, Func<TimeSpan> replayElapsed) : ILoopback
{
    public void Take(SimSample? sample) { }

    public ILoopbackReader For(PluginManifest plugin) => new Reader(Path.Combine(folder, plugin.Id, "example-status.jsonl"), replayElapsed);

    private sealed class Reader(string timeline, Func<TimeSpan> replayElapsed) : ILoopbackReader
    {
        public Task<Answer<string>> GetAsync(string path, CancellationToken ct)
        {
            try
            {
                var latest = Answer.CantTell<string>("not started");
                var elapsed = replayElapsed().TotalSeconds;
                foreach (var line in File.ReadLines(timeline).Where(l => !string.IsNullOrWhiteSpace(l)))
                {
                    using var doc = System.Text.Json.JsonDocument.Parse(line);
                    if (doc.RootElement.GetProperty("t").GetDouble() > elapsed) break;
                    latest = Answer.Of(line);
                }
                return Task.FromResult(latest);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or KeyNotFoundException)
            {
                return Task.FromResult(Answer.CantTell<string>(e.GetType().Name));
            }
        }
    }
}
