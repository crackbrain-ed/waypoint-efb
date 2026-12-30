using System.Runtime.ExceptionServices;

namespace WayPoint.App;

/// <summary>
/// The way onto the thread of the windows, for posts and for every await begun there. Windows Forms' own throws once that thread's
/// loop has ended, on a thread where nothing catches it.
/// </summary>
internal sealed class WindowsThread : SynchronizationContext
{
    private readonly int _thread = Environment.CurrentManagedThreadId;
    private readonly WindowsFormsSynchronizationContext _loop;
    private readonly Action<string>? _log;
    private readonly TaskCompletionSource _over = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _told;

    /// <summary>Made on the thread itself, and not installed there: a thread that waits for tasks must not have it.</summary>
    public WindowsThread(Action<string>? log)
    {
        _log = log;
        var before = Current;
        // Its own window, which this makes, installs Windows Forms' one.
        _loop = new WindowsFormsSynchronizationContext();
        SetSynchronizationContext(before);
    }

    /// <summary>Every await begun on this thread comes back to it from here on.</summary>
    public static void Here(Action<string>? log)
    {
        if (Current is not WindowsThread) SetSynchronizationContext(new WindowsThread(log));
    }

    /// <summary>The loop has ended: nobody runs a post any more, and nobody waits for one.</summary>
    public void End() => _over.TrySetResult();

    public override void Post(SendOrPostCallback work, object? state)
    {
        if (!_over.Task.IsCompleted)
        {
            // Only the post is tried here. The work runs later, in the loop, and what it throws is told there.
            try
            {
                _loop.Post(work, state);
                return;
            }
            // The loop's window has gone a moment before End.
            catch (InvalidOperationException) { End(); }
        }
        // What an async void threw comes as a post too, and nobody else tells it.
        if (state is ExceptionDispatchInfo { SourceException: var fault }) _log?.Invoke($"Failed after the windows had closed: {fault}");
        else if (Interlocked.Exchange(ref _told, 1) == 0) _log?.Invoke("Work for a window came after the windows had closed. It was dropped.");
    }

    public override void Send(SendOrPostCallback work, object? state)
    {
        if (Environment.CurrentManagedThreadId == _thread)
        {
            work(state);
            return;
        }
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Post(_ =>
        {
            try
            {
                work(state);
                done.SetResult();
            }
            catch (Exception e) { done.SetException(e); }
        }, null);
        if (Task.WaitAny(done.Task, _over.Task) == 0) done.Task.GetAwaiter().GetResult();
    }

    public override SynchronizationContext CreateCopy() => this;
}
