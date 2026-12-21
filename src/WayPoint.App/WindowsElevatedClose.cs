using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using Microsoft.Win32.SafeHandles;
using WayPoint.Core.Sim;

namespace WayPoint.App;

/// <summary>Windows' answer to its question. Asked: yes, and its close was handed over.</summary>
public enum ElevatedAnswer { Asked, Declined, Failed }

/// <summary>A launch's answer, and the moment the program it started is over; the ids stay held until then.</summary>
internal readonly record struct Launched(ElevatedAnswer Answer, Task Over)
{
    public static implicit operator Launched(ElevatedAnswer answer) => new(answer, Task.CompletedTask);
}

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
    /// <summary>The longest wayPoint waits for Windows' question to be answered; after it, the answer is no.</summary>
    internal static readonly TimeSpan AnswerCap = TimeSpan.FromSeconds(150);
    private static readonly TimeSpan ExitWait = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan ExitCap = TimeSpan.FromMinutes(2);

    private readonly Func<IReadOnlyList<int>, Launched> _launch;
    private readonly TimeSpan _gather;
    private readonly TimeSpan _cap;
    private readonly Func<SafeProcessHandle, bool> _ended;
    private readonly Action<string>? _log;
    private readonly Lock _gate = new();
    // One question on screen at a time, across rounds.
    private readonly SemaphoreSlim _launching = new(1, 1);
    private int? _round;
    private Batch? _open;
    private bool _asked;

    public WindowsElevatedClose(SimSourceKind kind, Action<string>? log)
        : this(ids => Launch(ids, Process.Start, ExitWait, ExitCap), TimeSpan.FromSeconds(1), ToolProcess.Ended, log, AnswerCap)
    {
        if (kind != SimSourceKind.Real) throw new InvalidOperationException("Only a real run may ask Windows to close a program.");
    }

    internal WindowsElevatedClose(Func<IReadOnlyList<int>, Launched> launch, TimeSpan gather, Func<SafeProcessHandle, bool> ended,
        Action<string>? log, TimeSpan? cap = null) => (_launch, _gather, _ended, _log, _cap) = (launch, gather, ended, log, cap ?? AnswerCap);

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
    /// <param name="ct">Cancelled before the question: the process is left out of it.</param>
    public async Task<ElevatedAnswer?> AskAsync(SafeProcessHandle handle, int id, CancellationToken ct)
    {
        Batch batch;
        var held = false;
        lock (_gate)
        {
            if (_asked) return null;
            if (_open is null)
            {
                _open = batch = new Batch(_round);
                _ = Task.Run(() => Gathered(batch), CancellationToken.None);
            }
            else batch = _open;
            if (batch.Entries.Count >= Most) return null;
            // Kept from closing while it waits, so the id can't pass to another program before the question.
            handle.DangerousAddRef(ref held);
            batch.Entries.Add(new(handle, id, ct));
        }
        var answers = await batch.Done.Task.WaitAsync(ct);
        return answers.TryGetValue(id, out var answer) ? answer : null;
    }

    private async Task Gathered(Batch batch)
    {
        Dictionary<int, ElevatedAnswer> answers = [];
        Task<Launched>? launching = null;
        var slot = false;
        var marked = false;
        try
        {
            await Task.Delay(_gather);
            lock (_gate)
            {
                if (_open == batch) _open = null;
                // The round's one question is taken only by a batch that will show it.
                if (_round == batch.Round && !_asked && Left(batch).Count > 0) _asked = marked = true;
            }
            if (!marked && Left(batch).Count == 0) return;
            slot = await _launching.WaitAsync(_cap);
            var left = Left(batch);
            if (!slot || left.Count == 0)
            {
                if (left.Count > 0)
                {
                    _log?.Invoke("Windows' question was not answered in time.");
                    foreach (var id in left) answers[id] = ElevatedAnswer.Declined;
                }
                else if (marked) lock (_gate) if (_round == batch.Round) _asked = false;
                return;
            }
            _log?.Invoke($"Asking Windows to close {left.Count} programs that run as administrator.");
            launching = Task.Run(() => _launch(left));
            ElevatedAnswer answer;
            try { answer = (await launching.WaitAsync(_cap)).Answer; }
            catch (TimeoutException)
            {
                _log?.Invoke("Windows' question was not answered in time.");
                answer = ElevatedAnswer.Declined;
            }
            if (answer == ElevatedAnswer.Declined && launching.IsCompleted) _log?.Invoke("Windows' question was not answered with yes.");
            if (answer == ElevatedAnswer.Failed) _log?.Invoke("Windows' close could not be started: answered failed.");
            foreach (var id in left) answers[id] = answer;
        }
        catch (Exception e)
        {
            _log?.Invoke($"Asking Windows to close broke: answered refused ({e.GetType().Name}).");
            answers.Clear();
        }
        finally
        {
            batch.Done.TrySetResult(answers);
            _ = Release(batch, launching, slot);
        }
    }

    /// <summary>The slot once the launch is back; the ids once the program it started is over, never sooner.</summary>
    private async Task Release(Batch batch, Task<Launched>? launching, bool slot)
    {
        Task over = Task.CompletedTask;
        try
        {
            if (launching is not null) over = (await launching).Over;
        }
        catch (Exception) { }
        finally
        {
            if (slot) _launching.Release();
        }
        try { await over; }
        catch (Exception) { }
        finally
        {
            foreach (var entry in batch.Entries) entry.Handle.DangerousRelease();
        }
    }

    /// <summary>Ids still waiting and still running on their checked handle.</summary>
    private List<int> Left(Batch batch) =>
        [.. batch.Entries.Where(e => !e.Ct.IsCancellationRequested && !Ended(e.Handle)).Select(e => e.Id).Distinct()];

    private bool Ended(SafeProcessHandle handle)
    {
        try { return _ended(handle); }
        catch (ObjectDisposedException) { return true; }
    }

    /// <summary>Starts Windows' close; back once Windows' question is answered. Taskkill only asks, so it is over soon after.</summary>
    internal static Launched Launch(IReadOnlyList<int> ids, Func<ProcessStartInfo, Process?> start, TimeSpan exitWait, TimeSpan exitCap)
    {
        Process? process;
        try { process = start(Command(ids)); }
        catch (Win32Exception e) when (e.NativeErrorCode == Cancelled) { return ElevatedAnswer.Declined; }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or IOException) { return ElevatedAnswer.Failed; }
        if (process is null) return ElevatedAnswer.Asked;
        if (Exited(process, exitWait))
        {
            process.Dispose();
            return ElevatedAnswer.Asked;
        }
        // Still running: the ids stay held until it is over, or the longer wait ends.
        return new(ElevatedAnswer.Asked, Task.Run(() =>
        {
            try { Exited(process, exitCap); }
            finally { process.Dispose(); }
        }));
    }

    private static bool Exited(Process process, TimeSpan wait)
    {
        try { return process.WaitForExit(wait); }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception) { return true; }
    }

    private sealed record Entry(SafeProcessHandle Handle, int Id, CancellationToken Ct);

    private sealed class Batch(int? round)
    {
        public int? Round { get; } = round;
        public List<Entry> Entries { get; } = [];
        public TaskCompletionSource<IReadOnlyDictionary<int, ElevatedAnswer>> Done { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
