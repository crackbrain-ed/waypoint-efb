using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using Microsoft.Win32.SafeHandles;
using WayPoint.Core.Sim;

namespace WayPoint.App;

/// <summary>Windows' answer to its question. Asked: yes, and its close was handed over.</summary>
public enum ElevatedAnswer { Asked, Declined, Failed }

/// <summary>
/// Asks Windows, once per closing round, to have its own taskkill ask programs that run as administrator to close, as
/// pressing X does: never forced, never for a program that was not checked. wayPoint itself never runs as
/// administrator; Windows' own question is the pilot's to answer. The only file that runs taskkill.
/// </summary>
public sealed class WindowsElevatedClose
{
    /// <summary>The most programs one question hands over.</summary>
    public const int Most = 16;
    private const int Cancelled = 1223;

    private readonly Func<IReadOnlyList<int>, ElevatedAnswer> _launch;
    private readonly TimeSpan _gather;
    private readonly Func<SafeProcessHandle, bool> _ended;
    private readonly Action<string>? _log;
    private readonly Lock _gate = new();
    private int? _round;
    private Batch? _open;
    private bool _asked;

    public WindowsElevatedClose(SimSourceKind kind, Action<string>? log)
        : this(Launch, TimeSpan.FromSeconds(1), ToolProcess.Ended, log)
    {
        if (kind != SimSourceKind.Real) throw new InvalidOperationException("Only a real run may ask Windows to close a program.");
    }

    internal WindowsElevatedClose(Func<IReadOnlyList<int>, ElevatedAnswer> launch, TimeSpan gather, Func<SafeProcessHandle, bool> ended,
        Action<string>? log) => (_launch, _gather, _ended, _log) = (launch, gather, ended, log);

    /// <summary>The program and its words: System32's taskkill, and only "/PID n" for each, at most <see cref="Most"/>.</summary>
    internal static ProcessStartInfo Command(IReadOnlyList<int> ids) =>
        new(Path.Combine(Environment.SystemDirectory, "taskkill.exe"),
            string.Join(' ', ids.Take(Most).Select(id => "/PID " + id.ToString(CultureInfo.InvariantCulture))))
        {
            UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden,
        };

    /// <summary>A closing round starts: its first program that runs as administrator may ask once more.</summary>
    public void NewRound(int round)
    {
        lock (_gate)
        {
            if (_round == round) return;
            (_round, _open, _asked) = (round, null, false);
        }
    }

    /// <summary>
    /// Hands over a process whose own close was refused. Programs handed over within the gather share one question; one
    /// handed over after the question of its round gets null, as does one that ended or was dropped before it.
    /// </summary>
    /// <param name="handle">Held by the caller until its wait ends; checked again just before the question.</param>
    public async Task<ElevatedAnswer?> AskAsync(SafeProcessHandle handle, int id, CancellationToken ct)
    {
        Batch batch;
        var held = false;
        lock (_gate)
        {
            if (_asked) return null;
            if (_open is null)
            {
                _open = batch = new Batch();
                _ = Task.Run(() => Gathered(batch), CancellationToken.None);
            }
            else batch = _open;
            if (batch.Entries.Count >= Most) return null;
            // Kept from closing while it waits, so the id can't pass to another program before the question.
            handle.DangerousAddRef(ref held);
            batch.Entries.Add((handle, id));
        }
        var answers = await batch.Done.Task.WaitAsync(ct);
        return answers.TryGetValue(id, out var answer) ? answer : null;
    }

    private async Task Gathered(Batch batch)
    {
        Dictionary<int, ElevatedAnswer> answers = [];
        List<(SafeProcessHandle Handle, int Id)> entries;
        try
        {
            await Task.Delay(_gather);
            lock (_gate)
            {
                _asked |= _open == batch;
                if (_open == batch) _open = null;
                entries = [.. batch.Entries];
            }
            var left = entries.Where(e => !Ended(e.Handle)).Select(e => e.Id).Distinct().ToList();
            if (left.Count > 0)
            {
                _log?.Invoke($"Asking Windows to close {left.Count} programs that run as administrator.");
                var answer = _launch(left);
                if (answer == ElevatedAnswer.Declined) _log?.Invoke("Windows' question was not answered with yes.");
                if (answer == ElevatedAnswer.Failed) _log?.Invoke("Windows' close could not be started.");
                foreach (var id in left) answers[id] = answer;
            }
        }
        catch (Exception e)
        {
            _log?.Invoke($"Asking Windows to close failed: {e.GetType().Name}");
            answers.Clear();
        }
        finally
        {
            lock (_gate) entries = [.. batch.Entries];
            foreach (var (handle, _) in entries) handle.DangerousRelease();
            batch.Done.TrySetResult(answers);
        }
    }

    private bool Ended(SafeProcessHandle handle)
    {
        try { return _ended(handle); }
        catch (ObjectDisposedException) { return true; }
    }

    private static ElevatedAnswer Launch(IReadOnlyList<int> ids)
    {
        try
        {
            // Back once Windows' question is answered; taskkill only asks, so it is over at once.
            using var process = Process.Start(Command(ids));
            process?.WaitForExit(TimeSpan.FromSeconds(10));
            return ElevatedAnswer.Asked;
        }
        catch (Win32Exception e) when (e.NativeErrorCode == Cancelled) { return ElevatedAnswer.Declined; }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or IOException) { return ElevatedAnswer.Failed; }
    }

    private sealed class Batch
    {
        public List<(SafeProcessHandle Handle, int Id)> Entries { get; } = [];
        public TaskCompletionSource<IReadOnlyDictionary<int, ElevatedAnswer>> Done { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
