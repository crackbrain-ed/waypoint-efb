using System.Collections.Concurrent;
using System.Text;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Plugins;

/// <summary>
/// Where the <c>files.read</c>, <c>install.read</c> and <c>process.watch</c> of each plugin come from. All of it is about the
/// one program its manifest declares, and nothing is written. Whatever goes wrong is "can't tell", in words without a path.
/// </summary>
public sealed class PluginPc
{
    public const int MostBytes = 16 * 1024 * 1024;

    private readonly Func<ProgramAccess, bool> _found;
    private readonly Func<PluginManifest, bool?> _runs;
    private readonly Func<PluginManifest, (string Root, string Folder)?> _reads;

    private readonly Func<DateTimeOffset>? _written;
    private readonly Func<PluginManifest, IProgramLog?> _makeLog;
    private readonly ConcurrentDictionary<string, IProgramLog?> _logs = new(StringComparer.Ordinal);

    private PluginPc(Func<ProgramAccess, bool> found, Func<PluginManifest, bool?> runs, Func<PluginManifest, (string, string)?> reads, Func<PluginManifest, IProgramLog?> logs,
        Func<DateTimeOffset>? written = null) => (_found, _runs, _reads, _makeLog, _written) = (found, runs, reads, logs, written);

    /// <param name="runs">Whether a process of this name runs; null for "can't tell".</param>
    /// <param name="log">Where it is said that a program's log could not be read.</param>
    public static PluginPc Local(ProgramFinder finder, Func<string, bool?> runs, Action<string>? log = null) =>
        new(finder.Found, p => runs(p.Program!.Process), p => p.Program is { } program ? finder.ReadPlace(program) : null,
            p => new DailyLogFiles(p.Program!.DailyLog!, p.Program.Called ?? p.Name, () => finder.ReadFolder(p.Program), log ?? (_ => { })));

    /// <summary>Every program is there, and its files are in the folder with the plugin's id. Nothing is asked of this PC.</summary>
    /// <param name="runs">Whether this plugin's program runs; null for "can't tell".</param>
    /// <param name="written">When every file was written, in place of its own time.</param>
    /// <param name="logs">What stands for a plugin's daily log; without it none can be read.</param>
    public static PluginPc Invented(string folder, Func<PluginManifest, bool?> runs, Func<DateTimeOffset>? written = null, Func<PluginManifest, IProgramLog?>? logs = null) =>
        new(_ => true, runs, p => p.Program is { Reads.Count: > 0 } ? (folder, Path.Combine(folder, p.Id)) : null, logs ?? (_ => null), written);

    /// <summary>The daily log this plugin declares, the same object each time; null when it declares none.</summary>
    public IProgramLog? LogOf(PluginManifest plugin) => plugin.Program?.DailyLog is null ? null : _logs.GetOrAdd(plugin.Id, _ => _makeLog(plugin));

    /// <summary>The service of this type for this plugin alone; null for one that is not from here. Each is an object of its own, so none leads to another.</summary>
    public IHostService? For(PluginManifest plugin, Type service) =>
        service == typeof(IInstallReader) ? new Install(this, plugin.Program)
        : service == typeof(IOwnProcess) ? new Watch(this, plugin)
        : service == typeof(IRootedFiles) ? new Files(this, plugin) : null;

    private sealed class Install(PluginPc of, ProgramAccess? program) : IInstallReader
    {
        public Answer<bool> Found() => program is null ? Answer.CantTell<bool>("no program declared") : Answer.Of(of._found(program));
    }

    private sealed class Watch(PluginPc of, PluginManifest plugin) : IOwnProcess
    {
        public Answer<bool> Running() => plugin.Program is not null && of._runs(plugin) is { } runs ? Answer.Of(runs)
            : Answer.CantTell<bool>(plugin.Program is null ? "no program declared" : "the processes were not read");
    }

    private sealed class Files(PluginPc of, PluginManifest plugin) : IRootedFiles
    {
        public async Task<Answer<FileText>> ReadAsync(string path, CancellationToken ct)
        {
            static Answer<FileText> No(string why) => Answer.CantTell<FileText>(why);
            if (!ManifestCheck.IsOwnPath(path)) return No("not a path below its folder");
            if (of._reads(plugin) is not { } place) return No("no folder");
            try
            {
                var file = Path.Combine(place.Folder, path);
                if (Linked(place.Root, file)) return No("a link");
                await using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, useAsync: true);
                // Of the open file: another may stand under its name by now.
                var at = of._written?.Invoke() ?? new DateTimeOffset(File.GetLastWriteTimeUtc(stream.SafeFileHandle), TimeSpan.Zero);
                return await TextAsync(stream, MostBytes, ct, plugin.Program!.ReadsLatin1 ? Encoding.Latin1 : null) is { } text ? Answer.Of(new FileText(text, at)) : No("too long");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return No(e.GetType().Name);
            }
        }

        /// <summary>On the thread of the plugin's own call, which the guard gives up when it takes too long.</summary>
        public Task<Answer<bool>> LinesBackAsync(Func<string, bool> found, CancellationToken ct) =>
            Task.FromResult(of.LogOf(plugin)?.Back(found, ct) is { } did ? Answer.Of(did) : Answer.CantTell<bool>("the log was not read"));
    }

    /// <summary>Whether anything below the root, on the way to the file or the file itself, stands for another place.</summary>
    private static bool Linked(string root, string file)
    {
        var at = root;
        foreach (var part in Path.GetRelativePath(root, file).Split(Path.DirectorySeparatorChar))
            if (new FileInfo(at = Path.Combine(at, part)).LinkTarget is not null) return true;
        return false;
    }

    /// <summary>All of it as text, or null when it is longer than this.</summary>
    /// <param name="encoding">UTF-8 when none is given.</param>
    internal static async Task<string?> TextAsync(Stream from, int most, CancellationToken ct, Encoding? encoding = null)
    {
        using var held = new MemoryStream();
        var buffer = new byte[16384];
        for (int read; (read = await from.ReadAsync(buffer, ct)) > 0;)
        {
            if (held.Length + read > most) return null;
            held.Write(buffer, 0, read);
        }
        var bytes = held.GetBuffer().AsMemory(0, (int)held.Length);
        // At once: a network's feed is some megabytes, every 15 seconds. A reader is only for what says it is no UTF-8.
        if (encoding is null && bytes.Span is not ([0xFE or 0xFF, 0xFE or 0xFF, ..] or [0, 0, 0xFE, 0xFF, ..]))
            return Encoding.UTF8.GetString((bytes.Span is [0xEF, 0xBB, 0xBF, ..] ? bytes[3..] : bytes).Span);
        held.Position = 0;
        using var text = new StreamReader(held, encoding ?? Encoding.UTF8);
        return text.ReadToEnd();
    }
}
