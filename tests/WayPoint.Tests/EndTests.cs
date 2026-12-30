using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using WayPoint.App;
using WayPoint.Core.Recording;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>wayPoint closes while work still comes in. No window here is ever shown.</summary>
public sealed class EndTests
{
    /// <summary>A thread as the program's: a loop, then its end, and the thread goes on after it.</summary>
    private sealed class Windows : IDisposable
    {
        private readonly TaskCompletionSource<WindowsThread> _made = new();
        private readonly TaskCompletionSource _left = new(), _mayEnd = new(), _ended = new(), _mayGo = new();
        private readonly Thread _thread;
        public List<string> Log { get; } = [];
        public List<Exception> Faults { get; } = [];
        public WindowsThread Way => _made.Task.Result;

        /// <param name="unsaid">The loop's own window has gone, and a post is refused, before the end is said.</param>
        public Windows(Action<WindowsThread>? before = null, bool unsaid = false)
        {
            _thread = new Thread(() =>
            {
                Application.ThreadException += (_, e) => Faults.Add(e.Exception);
                var way = new WindowsThread(Log.Add);
                SynchronizationContext.SetSynchronizationContext(way);
                before?.Invoke(way);
                _made.SetResult(way);
                Application.Run();
                _left.SetResult();
                _mayEnd.Task.Wait();
                if (unsaid) Private<Control>(Private<WindowsFormsSynchronizationContext>(way, "_loop"), "_controlToSendTo").Dispose();
                else way.End();
                _ended.SetResult();
                _mayGo.Task.Wait();
            }) { IsBackground = true };
            _thread.SetApartmentState(ApartmentState.STA);
            _thread.Start();
        }

        private static T Private<T>(object of, string field) =>
            (T)of.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(of)!;

        public Task Leave()
        {
            Way.Post(_ => Application.ExitThread(), null);
            return _left.Task.WaitAsync(Hung);
        }

        public Task End()
        {
            _mayEnd.TrySetResult();
            return _ended.Task.WaitAsync(Hung);
        }

        public void Dispose()
        {
            _mayEnd.TrySetResult();
            _mayGo.TrySetResult();
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Work_runs_until_the_loop_has_ended_and_is_dropped_quietly_after_it(bool unsaid)
    {
        var ran = new List<string>();
        var read = new TaskCompletionSource();
        async void Waits()
        {
            await read.Task;
            ran.Add("await");
        }
        using var windows = new Windows(way => way.Post(_ => ran.Add("before the loop"), null), unsaid);
        windows.Way.Send(_ => ran.Add("in the loop"), null);
        windows.Way.Send(_ => Waits(), null);
        await windows.Leave();
        await windows.End();
        Assert.Equal(["before the loop", "in the loop"], ran);
        Assert.Empty(windows.Log);

        windows.Way.Post(_ => ran.Add("post"), null);
        read.SetResult();
        windows.Way.Send(_ => ran.Add("send"), null);
        Assert.Equal(2, ran.Count);
        Assert.Single(windows.Log);
    }

    [Fact]
    public async Task What_the_work_itself_throws_is_told()
    {
        using var windows = new Windows();
        windows.Way.Post(_ => throw new InvalidOperationException("example fault"), null);
        Assert.Equal("example answer", Assert.Throws<InvalidOperationException>(() => windows.Way.Send(_ => throw new InvalidOperationException("example answer"), null)).Message);
        var read = new TaskCompletionSource();
        async void Waits()
        {
            await read.Task.ConfigureAwait(false);
            throw new InvalidOperationException("example late fault");
        }
        windows.Way.Send(_ => Waits(), null);
        await windows.Leave();
        await windows.End();
        Assert.Equal("example fault", Assert.Single(windows.Faults).Message);
        Assert.Empty(windows.Log);
        read.SetResult();
        Assert.Contains(windows.Log, l => l.Contains("example late fault", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_call_that_waits_for_the_windows_is_let_go_when_they_have_ended()
    {
        using var windows = new Windows();
        await windows.Leave();
        var ran = false;
        var call = Task.Factory.StartNew(() => windows.Way.Send(_ => ran = true, null), TaskCreationOptions.LongRunning);
        await windows.End();
        await call.WaitAsync(Hung);
        Assert.False(ran);
    }

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wide, IntPtr @long);

    [Theory]
    [InlineData(1, 1)]
    [InlineData(0, 0)]
    public async Task Windows_that_ends_is_heard_before_it_goes_on_and_not_when_another_program_stops_it(int ends, int heard)
    {
        const int asks = 0x11, tells = 0x16;
        var told = 0;
        using var windows = new Windows();
        windows.Way.Send(_ =>
        {
            using var form = new Form();
            var handle = form.Handle;
            TrayIcon.OnWindowsEnd(form, () => told++);
            Assert.Equal(1, SendMessage(handle, asks, 0, 0));
            Assert.Equal(0, told);
            SendMessage(handle, tells, ends, 0);
        }, null);
        Assert.Equal(heard, told);
        await windows.Leave();
    }

    /// <param name="closed">wayPoint is closed; else only what it does first, and while Windows ends.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task What_was_read_and_pressed_before_the_end_is_in_the_file_and_a_sim_that_hangs_holds_nothing(bool closed)
    {
        using var folder = new TempFolder();
        await using var run = await HandledRun.Start(folder: folder);
        run.Source.Hangs = closed;
        run.Window.PrepareGate = new();
        using var file = FlightStore.Open(folder.Db);
        string Id() => run.Host.Latest.Flight!.Id;
        DateTimeOffset? Saved() => file.LoadTrack(Id()).LastOrDefault()?.At;
        DateTimeOffset? Read() => run.Host.Latest.Sim.LastSampleAt;
        // On the way, with a press begun before it and a reading that stands in memory only.
        await run.Fly(() => run.Window.PrepareBegan.Task.IsCompleted && Saved() is { } saved && saved < Read(), everySecond: true);
        var last = Read();
        Assert.True(Saved() < last);

        if (closed) await run.Host.StopWorker().WaitAsync(Hung);
        else run.Host.SaveNow();
        Assert.Equal(last, Saved());
        Assert.Contains(file.LoadEvents(Id()), e => e.Kind == EventKind.TrackerPressed);
        Assert.Equal(closed, run.Host.Log.Any(l => l.StartsWith("wayPoint closes without waiting", StringComparison.Ordinal)));
    }
}
