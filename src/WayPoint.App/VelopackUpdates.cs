using System.Net.Http;
using System.Reflection;
using Velopack;
using GithubSource = Velopack.Sources.GithubSource;
using HttpClientFileDownloader = Velopack.Sources.HttpClientFileDownloader;
using WayPoint.Core.Updates;

namespace WayPoint.App;

/// <summary>Updates from wayPoint's GitHub releases through Velopack. A public repository: no token.</summary>
internal sealed class VelopackUpdates : IUpdateSource
{
    public const string Releases = "https://github.com/crackbrain-ed/waypoint-efb";

    /// <summary>This program's version and build, from its own file.</summary>
    public static ProgramBuild ThisBuild()
    {
        var program = typeof(VelopackUpdates).Assembly;
        return ProgramBuild.Own(program.GetName().Version, program.GetCustomAttribute<AssemblyFileVersionAttribute>()?.Version);
    }

    private readonly UpdateManager? _manager;
    private readonly Parts _parts = new();
    private UpdateInfo? _found;

    public VelopackUpdates(Action<string> log)
    {
        try { _manager = new UpdateManager(new GithubSource(Releases, null, false, _parts)); }
        catch (Exception e) { log($"Updates: Velopack could not start ({e.GetType().Name})."); }
    }

    public bool Installed => _manager?.IsInstalled == true;

    public async Task<string?> FindAsync(CancellationToken ct)
    {
        _found = await _manager!.CheckForUpdatesAsync().WaitAsync(ct);
        return _found?.TargetFullRelease.Version.ToString();
    }

    public Task DownloadAsync(Action<bool> moved, CancellationToken ct)
    {
        _parts.Moved = moved;
        return _manager!.DownloadUpdatesAsync(_found!, null, ct);
    }

    /// <summary>Tells of each part as it is written. Velopack's own progress goes in steps of some percent, and a slow line needs minutes for one.</summary>
    internal sealed class Parts : HttpClientFileDownloader
    {
        public Action<bool> Moved = _ => { };
        private int _open;

        protected override async Task DownloadToStreamInternal(HttpClient client, string requestUri, Stream destination, Action<int>? progress = null, CancellationToken cancelToken = default)
        {
            Interlocked.Increment(ref _open);
            Moved(true);
            try { await base.DownloadToStreamInternal(client, requestUri, new Told(destination, () => Moved(true)), progress, cancelToken); }
            finally { Moved(Interlocked.Decrement(ref _open) > 0); }
        }
    }

    internal sealed class Told(Stream to, Action wrote) : Stream
    {
        public override bool CanRead => false;
        public override bool CanSeek => to.CanSeek;
        public override bool CanWrite => true;
        public override long Length => to.Length;
        public override long Position { get => to.Position; set => to.Position = value; }
        public override void Flush() => to.Flush();
        public override Task FlushAsync(CancellationToken ct) => to.FlushAsync(ct);
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => to.Seek(offset, origin);
        public override void SetLength(long value) => to.SetLength(value);
        public override void Write(byte[] buffer, int offset, int count)
        {
            to.Write(buffer, offset, count);
            wrote();
        }

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken ct) => WriteAsync(buffer.AsMemory(offset, count), ct).AsTask();
        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default)
        {
            await to.WriteAsync(buffer, ct);
            wrote();
        }
    }

    /// <summary>The updater waits for wayPoint to close the normal way, then puts the new version in and starts it.</summary>
    public void Apply() => _manager!.WaitExitThenApplyUpdates(_found?.TargetFullRelease, silent: false, restart: true);
}
