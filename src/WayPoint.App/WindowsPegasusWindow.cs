using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Windows.Automation;
using Microsoft.Win32.SafeHandles;
using WayPoint.Core.Pegasus;
using WayPoint.Core.Sim;

namespace WayPoint.App;

/// <summary>The calls a test stands in for.</summary>
/// <param name="Offscreen">Given an element's name and what Windows says of it.</param>
/// <param name="BeforePress">Runs between the second look and the press.</param>
internal sealed record PegasusCalls(
    Func<SafeProcessHandle, string?> PathOf, Func<SafeProcessHandle, bool?> Higher, Func<string, bool, bool> Offscreen, Action BeforePress);

/// <summary>
/// Reads Pegasus's window through UI Automation and presses one of its known buttons with that button's own action. It
/// types nothing, sends no key or mouse, and neither shows nor moves a window. The only file that uses UI Automation,
/// and no text read from the window leaves it.
/// </summary>
public sealed class WindowsPegasusWindow : IPegasusWindow
{
    private static readonly TimeSpan LookLimit = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan PressLimit = TimeSpan.FromSeconds(10);
    private const int MaxElements = 2000;
    private const int Free = 0, Claimed = 1, GivenUp = 2;
    private static readonly string[] Warnings = ["warning", "error", "failed", "rejected", "invalid", "could not", "unable", "required"];

    private readonly PegasusNames _names;
    private readonly Func<string?> _processName;
    private readonly PegasusCalls _calls;
    private readonly object _gate = new();
    /// <summary>The call into the window under way. While one hangs, no other is made.</summary>
    private Task _running = Task.CompletedTask;

    public WindowsPegasusWindow(SimSourceKind kind, PegasusNames names, Func<string?> processName)
        : this(kind, names, processName, null) { }

    internal WindowsPegasusWindow(SimSourceKind kind, PegasusNames names, Func<string?> processName, PegasusCalls? calls)
    {
        if (kind != SimSourceKind.Real) throw new InvalidOperationException("Only a real run may read or press in Pegasus.");
        (_names, _processName) = (names, processName);
        _calls = calls ?? RealCalls;
    }

    internal static PegasusCalls RealCalls { get; } = new(ToolProcess.PathOf, ToolProcess.Higher, (_, off) => off, () => { });

    public async Task<PegasusLook> LookAsync(string? executable, PegasusFlight? flight, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            if (Run(() => Read(executable, flight).Look) is not { } reading) return new(WindowReach.CantRead);
            return await reading.WaitAsync(LookLimit, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception) { return new(WindowReach.CantRead); }
    }

    public async Task<PressAnswer> PressAsync(
        PegasusControl control, PegasusLook seen, string? executable, PegasusFlight? flight, Func<bool> may, CancellationToken ct)
    {
        if (!_names.Proven(control)) return new(PressResult.NotPressed, "unproven");
        // Taken once: by the press, or by giving it up. A press given up can never happen late.
        var claim = new[] { Free };
        try
        {
            if (Run(() => Press(control, seen, executable, flight, may, claim)) is not { } pressing) return new(PressResult.NotPressed, "busy");
            return await pressing.WaitAsync(PressLimit, ct);
        }
        catch (Exception e)
        {
            var why = e is TimeoutException ? "time" : e is OperationCanceledException ? "given up" : "failed";
            var first = Interlocked.CompareExchange(ref claim[0], GivenUp, Free) == Free;
            return first ? new(PressResult.NotPressed, why) : new(PressResult.CantTell, why);
        }
    }

    /// <summary>Runs on a thread of its own, which is not waited for at exit; null while an earlier call hangs.</summary>
    private Task<T>? Run<T>(Func<T> call)
    {
        lock (_gate)
        {
            if (!_running.IsCompleted) return null;
            var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            var thread = new Thread(() =>
            {
                try { done.SetResult(call()); }
                catch (Exception e) { done.SetException(e); }
            }) { IsBackground = true };
            thread.SetApartmentState(ApartmentState.MTA);
            thread.Start();
            // Only once it runs: a thread that can't start must not count as a call that hangs.
            _running = done.Task;
            return done.Task;
        }
    }

    private sealed record Seen(PegasusLook Look, nint Window = 0, int Process = 0, IReadOnlyList<(PegasusControl Control, AutomationElement Element)>? Buttons = null, AutomationElement? Field = null);

    private PressAnswer Press(PegasusControl control, PegasusLook seen, string? executable, PegasusFlight? flight, Func<bool> may, int[] claim)
    {
        var now = Read(executable, flight);
        if (now.Look.Window != seen.Window || now.Look.Shape != seen.Shape) return new(PressResult.NotPressed, "changed");
        var found = now.Buttons?.Where(b => b.Control == control).ToList() ?? [];
        if (found.Count != 1 || now.Look.Control(control) != ControlState.Enabled) return new(PressResult.NotPressed, "control");
        var button = found[0].Element;
        // Read live, not from the look.
        if (!button.Current.IsEnabled || !button.TryGetCurrentPattern(InvokePattern.Pattern, out var pattern))
            return new(PressResult.NotPressed, "control");
        if (ToolProcess.ProcessOf(now.Window) != now.Process) return new(PressResult.NotPressed, "changed");
        _calls.BeforePress();
        // The look took a while: what is cheap to ask is asked again.
        if (!StillSo(control, now, button)) return new(PressResult.NotPressed, "changed");
        if (!may()) return new(PressResult.NotPressed, "may");
        if (Interlocked.CompareExchange(ref claim[0], Claimed, Free) != Free) return new(PressResult.NotPressed, "given up");
        try
        {
            ((InvokePattern)pattern).Invoke();
            return new(PressResult.Pressed);
        }
        catch (Exception)
        {
            return new(PressResult.CantTell, "failed");
        }
    }

    /// <summary>
    /// The same window, alone and not asking, the button still itself and, for Submit, the field still empty. A change
    /// within these few calls can't be seen.
    /// </summary>
    private bool StillSo(PegasusControl control, Seen seen, AutomationElement button)
    {
        try
        {
            using var process = Process.GetProcessById(seen.Process);
            var (listed, asking) = ToolProcess.Windows(process, ToolProcess.ProcessOf);
            var open = listed.Where(w => !ToolProcess.Minimised(w)).ToList();
            if (asking || open.Count != 1 || open[0] != seen.Window) return false;
            var now = button.Current;
            var name = now.Name ?? "";
            if (now.ControlType != ControlType.Button || !Located(control, seen, button, name)) return false;
            if (!now.IsEnabled || _calls.Offscreen(name, now.IsOffscreen)) return false;
            return control != PegasusControl.Submit || (seen.Field is { } field && Empty(field) == true);
        }
        // The program or an element of it is gone.
        catch (Exception) { return false; }
    }

    /// <summary>The button is still the one the look found: by its name, or alone in the one view of its class.</summary>
    private bool Located(PegasusControl control, Seen seen, AutomationElement button, string name)
    {
        if (_names.Of(control) is not { } locator) return false;
        if (locator.Find == PegasusFind.ByName) return locator.Name == name;
        if (name.Length != 0 || locator.InClass is not { Length: > 0 } inClass) return false;
        var walker = TreeWalker.ControlViewWalker;
        AutomationElement? holder = null;
        var holders = 0;
        for (var up = walker.GetParent(button); up is not null && up.Current.NativeWindowHandle != (int)seen.Window; up = walker.GetParent(up))
        {
            var cls = up.Current.ClassName;
            if (cls == _names.Header) return false;
            if (cls == inClass) (holder, holders) = (up, holders + 1);
        }
        if (holders != 1 || holder is null) return false;
        // Asked of that one element, never from the root.
        return holder.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button)).Count == 1;
    }

    private static readonly Regex UserLine = new(@"^\s*(\S+)\s+[—-]\s+([A-Z0-9]{3,4})-([A-Z0-9]{3,4})\s*$",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static bool Is(string? a, string? b) => string.Equals(a?.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>The user-info line against wayPoint's flight: the text never leaves this method.</summary>
    internal static BookingMatch LineMatch(IEnumerable<string> texts, PegasusFlight? flight)
    {
        if (flight is not { Complete: true }) return BookingMatch.Unknown;
        var lines = texts.Select(t => UserLine.Match(t)).Where(m => m.Success).ToList();
        if (lines.Count != 1) return BookingMatch.Unknown;
        var g = lines[0].Groups;
        return Is(g[1].Value, flight.Callsign) && Is(g[2].Value, flight.From) && Is(g[3].Value, flight.To)
            ? BookingMatch.Same : BookingMatch.Differs;
    }

    /// <summary>
    /// The booking's fields: the layout is not known, so the flight's values are looked for. A piece that is missing can't
    /// be told from another value, so only the user line says "differs".
    /// </summary>
    internal static BookingMatch FieldsMatch(IEnumerable<string> texts, PegasusFlight? flight, BookingMatch line)
    {
        if (flight is not { Complete: true }) return BookingMatch.Unknown;
        if (line == BookingMatch.Differs) return BookingMatch.Differs;
        var all = texts.Select(t => t.Trim()).ToList();
        static bool Starts(string text, string icao) => text.StartsWith(icao, StringComparison.OrdinalIgnoreCase)
            && (text.Length == icao.Length || !char.IsLetterOrDigit(text[icao.Length]));
        var from = all.FindIndex(t => Starts(t, flight.From!.Trim()));
        var to = Enumerable.Range(0, all.Count).Where(i => i != from).Select(i => (int?)i).FirstOrDefault(i => Starts(all[i!.Value], flight.To!.Trim()));
        return all.Any(t => Is(t, flight.Callsign)) && from >= 0 && to is not null ? BookingMatch.Same : BookingMatch.Unknown;
    }

    /// <summary>The texts of one booking's card at most: two cards have more.</summary>
    private const int CardTexts = 8;

    /// <summary>The bookings listed, against the flight. Only a single card can be told: each value must stand there once.</summary>
    internal static BookingMatch CardMatch(IReadOnlyList<string> texts, PegasusFlight? flight)
    {
        if (flight is not { Complete: true } || Is(flight.From!, flight.To) || texts.Count is 0 or > CardTexts) return BookingMatch.Unknown;
        int Times(string? value) => texts.Count(t => Is(t, value));
        if (Times(flight.Callsign) == 0) return BookingMatch.Differs;
        return Times(flight.Callsign) == 1 && Times(flight.From) == 1 && Times(flight.To) == 1 ? BookingMatch.Same : BookingMatch.Unknown;
    }

    /// <summary>Only whether the field is empty; the text goes no further.</summary>
    private static bool? Empty(AutomationElement field) => field.TryGetCurrentPattern(ValuePattern.Pattern, out var value)
        ? ((ValuePattern)value).Current.Value.Length == 0 : null;

    /// <summary>Finds the one program at the right path, its one window, and reads that.</summary>
    private Seen Read(string? executable, PegasusFlight? flight)
    {
        if (_processName() is not { } name) return new(new(WindowReach.NotRunning));
        var processes = Process.GetProcessesByName(name);
        List<SafeProcessHandle> held = [];
        try
        {
            List<(Process Process, SafeProcessHandle Handle)> here = [];
            var elsewhere = false;
            foreach (var process in processes.Where(p => p.Id != Environment.ProcessId))
            {
                var handle = ToolProcess.Open(process.Id, out var error);
                held.Add(handle);
                if (handle.IsInvalid)
                {
                    if (error == ToolProcess.ErrorInvalidParameter) continue;
                    return new(new(WindowReach.CantRead));
                }
                if (ToolProcess.Ended(handle)) continue;
                if (_calls.PathOf(handle) is not { } path) return new(new(WindowReach.CantRead));
                if (executable is null) return new(new(WindowReach.NoPath));
                if (ToolProcess.SamePath(path, executable)) here.Add((process, handle));
                else elsewhere = true;
            }
            if (here.Count == 0) return new(new(elsewhere ? WindowReach.OtherPlace : WindowReach.NotRunning));
            if (here.Count > 1) return new(new(WindowReach.SeveralPrograms));
            var (pegasus, its) = here[0];
            if (_calls.Higher(its) != false) return new(new(WindowReach.Elevated));

            var (listed, asking) = ToolProcess.Windows(pegasus, ToolProcess.ProcessOf);
            var windows = listed.Where(w => !ToolProcess.Minimised(w)).ToList();
            if (windows.Count == 0) return new(new PegasusLook(WindowReach.TrayOnly).Marked());
            if (ToolProcess.MadeAt(its) is not { } made) return new(new(WindowReach.CantRead));
            var (look, buttons, field) = Elements(windows[0], flight);
            look = look with { Window = $"{made:x}-{windows[0]:x}", Question = look.Question || asking || windows.Count > 1 };
            return new(look.Marked(), windows[0], pegasus.Id, buttons, field);
        }
        finally
        {
            foreach (var handle in held) handle.Dispose();
            foreach (var process in processes) process.Dispose();
        }
    }

    [Flags]
    private enum Within { None = 0, Select = 1, User = 2, Flight = 4, Pilot = 8, Booking = 16, Header = 32, List = 64, News = 128 }

    /// <summary>What the checked window holds, without its title and menu bars.</summary>
    private (PegasusLook, IReadOnlyList<(PegasusControl, AutomationElement)>, AutomationElement?) Elements(nint window, PegasusFlight? flight)
    {
        List<(PegasusControl Control, AutomationElement Element)> known = [];
        List<bool> pressable = [];
        // The buttons found by structure, and how many views of each class were met.
        var views = new Dictionary<PegasusControl, int>();
        var (other, unnamed, steps, cancels, fields, noFlight, noBookings, warns, loggedOut, sawContinue) = (0, 0, 0, 0, 0, false, false, false, false, false);
        var (buttons, mayEnd) = (0, false);
        Within seen = Within.None;
        List<string> userTexts = [], bookingTexts = [], cardTexts = [];
        bool? empty = null;
        AutomationElement? field = null;
        var walker = TreeWalker.ControlViewWalker;
        var next = new Stack<(AutomationElement Element, Within In, int Box)>();
        void Children(AutomationElement of, Within within, int box)
        {
            for (var child = walker.GetFirstChild(of); child is not null; child = walker.GetNextSibling(child))
            {
                next.Push((child, within, box));
                if (next.Count > MaxElements) throw new InvalidOperationException("The window holds too much.");
            }
        }
        // The one view of each structural control that holds the element now being read, by its own number.
        var boxes = new List<PegasusControl>();
        Children(AutomationElement.FromHandle(window), Within.None, -1);
        for (var taken = 0; next.TryPop(out var entry); taken++)
        {
            if (taken > MaxElements) throw new InvalidOperationException("The window holds too much.");
            var (element, within, box) = entry;
            var now = element.Current;
            var kind = now.ControlType;
            if (kind == ControlType.TitleBar || kind == ControlType.MenuBar) continue;
            var name = now.Name ?? "";
            if (kind == ControlType.Button)
            {
                if (!within.HasFlag(Within.Header)) buttons++;
                var structural = box >= 0 && !within.HasFlag(Within.Header) && name.Length == 0;
                if (structural)
                {
                    known.Add((boxes[box], element));
                    pressable.Add(now.IsEnabled && !_calls.Offscreen(name, now.IsOffscreen));
                    continue;
                }
                var control = _names.Controls.FirstOrDefault(c => c.Find == PegasusFind.ByName && c.Name is { Length: > 0 } n && n == name);
                if (control is not null)
                {
                    known.Add((control.Control, element));
                    // Off the screen it counts, but is never pressed.
                    pressable.Add(now.IsEnabled && !_calls.Offscreen(name, now.IsOffscreen));
                    sawContinue |= control.Control == PegasusControl.Continue;
                }
                else if (_names.StepBar.Contains(name)) steps++;
                else if (name == _names.Cancel) cancels++;
                else if (name.Length == 0) unnamed++;
                else other++;
                continue;
            }
            if (kind == ControlType.Edit)
            {
                fields++;
                (field, empty) = (element, Empty(element));
                continue;
            }
            if (kind == ControlType.Text)
            {
                if (name == _names.NotLoggedIn) loggedOut = true;
                // Only Pegasus's own line, whole: the event table's other lines say nothing here.
                if (name.Trim() == _names.MayEnd && !_calls.Offscreen(name, now.IsOffscreen)) mayEnd = true;
                if (within.HasFlag(Within.User)) userTexts.Add(name);
                if (within.HasFlag(Within.Booking)) bookingTexts.Add(name);
                if (within.HasFlag(Within.List)) cardTexts.Add(name);
                if (name == _names.NoFlight || name.StartsWith(_names.NoBookings, StringComparison.Ordinal))
                {
                    if (!_calls.Offscreen(name, now.IsOffscreen))
                    {
                        noFlight |= name == _names.NoFlight;
                        noBookings |= name.StartsWith(_names.NoBookings, StringComparison.Ordinal);
                    }
                }
                // The airline's news titles in the pilot view are no warnings of Pegasus's.
                warns |= !within.HasFlag(Within.News) && Warnings.Any(w => name.Contains(w, StringComparison.OrdinalIgnoreCase));
            }
            var cls = now.ClassName ?? "";
            var inside = within;
            var inBox = box;
            if (cls == _names.SelectView) inside |= Within.Select;
            if (cls == _names.CardList && kind == ControlType.List && within.HasFlag(Within.Select)) inside |= Within.List;
            if (cls == _names.CardList && within.HasFlag(Within.Pilot)) inside |= Within.News;
            if (cls == _names.UserInfo) inside |= Within.User;
            if (cls == _names.FlightView) inside |= Within.Flight;
            if (cls == _names.PilotView) inside |= Within.Pilot;
            if (cls == _names.BookingView) inside |= Within.Booking;
            if (cls == _names.Header) inside |= Within.Header;
            seen |= inside & ~within;
            foreach (var locator in _names.Controls.Where(c => c.Find == PegasusFind.OnlyButtonIn && c.InClass is { Length: > 0 } && c.InClass == cls))
            {
                views[locator.Control] = views.GetValueOrDefault(locator.Control) + 1;
                boxes.Add(locator.Control);
                inBox = boxes.Count - 1;
            }
            Children(element, inside, inBox);
        }

        var states = new Dictionary<PegasusControl, ControlState>();
        foreach (var control in Enum.GetValues<PegasusControl>())
        {
            var mine = Enumerable.Range(0, known.Count).Where(i => known[i].Control == control).ToList();
            if (views.GetValueOrDefault(control) > 1) states[control] = ControlState.Several;
            else if (mine.Count == 0) continue;
            else states[control] = mine.Count > 1 ? ControlState.Several : pressable[mine[0]] ? ControlState.Enabled : ControlState.Disabled;
        }
        var view = seen.HasFlag(Within.Flight) && seen.HasFlag(Within.Booking) ? PegasusView.Booking
            : seen.HasFlag(Within.Flight) && seen.HasFlag(Within.Pilot) ? PegasusView.Pilot
            : seen.HasFlag(Within.Select) ? PegasusView.Select
            : !seen.HasFlag(Within.Flight) && sawContinue && loggedOut ? PegasusView.Notice
            : PegasusView.Other;
        var line = LineMatch(userTexts, flight);
        return (new PegasusLook(WindowReach.Open)
        {
            Controls = states, NoFlight = noFlight, NoBookings = noBookings, Question = warns && view != PegasusView.Notice, OtherButtons = other,
            UnnamedButtons = unnamed, Cancels = cancels, TextFields = fields, FieldEmpty = fields == 1 ? empty : null,
            View = view, NotLoggedIn = loggedOut, StepButtons = steps, UserLine = line, MayEnd = mayEnd, Buttons = buttons,
            BookingFields = seen.HasFlag(Within.Booking) ? FieldsMatch(bookingTexts, flight, line) : BookingMatch.Unknown,
            Listed = view == PegasusView.Select ? CardMatch(cardTexts, flight) : BookingMatch.Unknown,
        }, known, fields == 1 ? field : null);
    }
}
