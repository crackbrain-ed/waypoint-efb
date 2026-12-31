using System.Threading.Channels;

namespace WayPoint.Core.Sim;

public sealed record SimLinkTiming
{
    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromSeconds(5);
    public TimeSpan PumpWait { get; init; } = TimeSpan.FromMilliseconds(500);
    public TimeSpan SilenceBeforeCheck { get; init; } = TimeSpan.FromSeconds(5);
    public TimeSpan CheckInterval { get; init; } = TimeSpan.FromSeconds(5);
}

/// <summary>Owns the life of the link to the sim on one background thread.</summary>
/// <param name="reads">All that is asked of the sim, looked up anew for each connection.</param>
public sealed class SimLinkSource(ISimLinkFactory factory, Func<SimReadList> reads, TimeProvider clock, SimLinkTiming timing, Action<string>? log = null) : ISimSource
{
    /// <param name="variables">The same for every connection.</param>
    public SimLinkSource(ISimLinkFactory factory, SimReadList variables, TimeProvider clock, SimLinkTiming timing, Action<string>? log = null)
        : this(factory, () => variables, clock, timing, log) { }

    /// <summary>Whether a declared variable counts now, by its key.</summary>
    public Func<string, bool>? Counts { get; init; }

    /// <inheritdoc cref="SimConnected.StartedAt"/>
    public Func<DateTimeOffset?>? SimStarted { get; init; }

    private string? _lastFailure;

    public SimSourceKind Kind => SimSourceKind.Real;
    public TimeProvider Clock => clock;

    public Task RunAsync(ChannelWriter<SimSignal> sink, CancellationToken ct)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        new Thread(() =>
        {
            try { Loop(sink, ct); }
            catch (OperationCanceledException) { }
            catch (Exception e) { log?.Invoke($"The sim source stopped: {e.Message}"); }
            finally { done.SetResult(); }
        })
        { IsBackground = true, Name = "sim link" }.Start();
        return done.Task;
    }

    private void Loop(ChannelWriter<SimSignal> sink, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            ISimLink? link = null;
            try
            {
                var variables = reads();
                link = factory.Open(variables);
                Report(null);
                Serve(link, variables, sink, ct);
            }
            catch (SimNotRunningException) { Report("The sim is not running; trying again every 5 s."); }
            catch (SimLinkLostException e) { Report(e.Message); }
            catch (Exception e) { Report($"Sim link error: {e.GetType().Name}: {e.Message}"); }

            if (link is not null)
            {
                // Stopping the program is not the sim closing: the flight stays open for the next start.
                if (!ct.IsCancellationRequested) sink.TryWrite(new SimClosed(clock.GetUtcNow()));
                try { link.Dispose(); }
                catch (Exception e) { log?.Invoke($"Closing the sim link failed: {e.Message}"); }
            }
            if (ct.IsCancellationRequested) break;
            Task.Delay(timing.RetryDelay, clock, ct).GetAwaiter().GetResult();
        }
    }

    /// <summary>Logs a failure once per change of state, not once per attempt.</summary>
    private void Report(string? failure)
    {
        if (failure == _lastFailure) return;
        log?.Invoke(failure ?? "Connected to the sim.");
        _lastFailure = failure;
    }

    /// <summary>Returns when the sim quits or the caller cancels.</summary>
    private void Serve(ISimLink link, SimReadList variables, ChannelWriter<SimSignal> sink, CancellationToken ct)
    {
        var assembler = new SampleAssembler(variables.Declared, counts: Counts);
        var airports = new AirportReader(log);
        var told = airports.Airports;
        var lastSample = clock.GetUtcNow();
        var lastCheck = lastSample;
        var quit = false;

        void Deliver(SimLinkMessage message)
        {
            var now = clock.GetUtcNow();
            SimSignal? signal = null;
            switch (message)
            {
                case LinkOpened m: signal = new SimConnected(now, SimVariables.DisplayName(m.ApplicationName)) { StartedAt = SimStarted?.Invoke() }; break;
                case LinkValue m:
                    if (assembler.Set(m.Field, m.Value, now) is { } sample) { signal = new SimSampled(now, sample); lastSample = now; }
                    break;
                case LinkText m: assembler.SetText(m.Field, m.Text); break;
                case LinkRejected m:
                    log?.Invoke($"The sim rejected '{SimVariables.Get(m.Field).Name}'.");
                    assembler.Reject(m.Field);
                    break;
                case LinkDeclared m: assembler.SetDeclared(m.Key, m.Value, now); break;
                case LinkDeclaredRejected m:
                    log?.Invoke($"The sim rejected '{variables.Declared.First(v => v.Key == m.Key).Variable.Name}'.");
                    assembler.RejectDeclared(m.Key);
                    break;
                case LinkPause m: signal = new SimPaused(now, m.Flags); break;
                case LinkRunning m: signal = new SimRunning(now, m.Running); break;
                case LinkFlightLoaded m:
                    if (!m.Initial)
                    {
                        assembler.ClearAtc();
                        assembler.ClearBrake();
                        airports.Forget();
                    }
                    signal = new SimFlightLoaded(now, m.IsMainMenu, m.Initial); break;
                case LinkAirport m: airports.Take(m); break;
                case LinkQuit: quit = true; break;
            }
            if (signal is not null) sink.TryWrite(signal);
            if (signal is SimSampled read) airports.Sampled(read.Sample);
            if (ReferenceEquals(told, airports.Airports)) return;
            told = airports.Airports;
            sink.TryWrite(new SimAirports(now, told));
        }

        void Ask(AirportAsk ask)
        {
            try
            {
                if (ask.Ident is { } ident) link.AskAirport(ask.Request, ask.Part, ident);
                else link.AskAirports(ask.Request);
            }
            // An older sim may lack the call. A link that is lost says so at the next pump.
            catch (Exception e)
            {
                airports.GiveUp();
                log?.Invoke($"The sim can't be asked for airports: {e.GetType().Name}.");
            }
        }

        while (!quit && !ct.IsCancellationRequested)
        {
            link.Pump(timing.PumpWait, Deliver);
            var now = clock.GetUtcNow();
            if (!quit && airports.Next(now) is { } ask) Ask(ask);
            if (now - lastSample >= timing.SilenceBeforeCheck && now - lastCheck >= timing.CheckInterval)
            {
                lastCheck = now;
                link.CheckAlive();
            }
        }
    }
}
