using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Windows.Automation;
using Microsoft.Win32.SafeHandles;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Sim;
using WayPoint.Core.Tracking;

namespace WayPoint.App;

/// <summary>The calls a test stands in for.</summary>
/// <param name="Asks">Told of each call into the window while it is read, by what is asked.</param>
/// <param name="Offscreen">Given an element's name and what Windows says of it.</param>
/// <param name="BeforePress">Runs between the second look and the press.</param>
/// <param name="Show">Brings a minimised window back without giving it the keyboard.</param>
internal sealed record OwnWindowCalls(
    Func<SafeProcessHandle, string?> PathOf, Func<SafeProcessHandle, bool?> Higher, Func<string, bool, bool> Offscreen, Action BeforePress, Action<string> Asks, Action<nint> Show);

/// <summary>
/// Where the <c>window.read</c> and <c>window.press</c> of each plugin come from. All of it is about the one window of the one
/// program its manifest declares, through UI Automation, and a button is pressed with its own action. It types nothing, sends no
/// key or mouse, and neither moves nor closes a window; a minimised one comes back where the core asks for it. The only file that
/// uses UI Automation. What it reads goes to the plugin whose window it is and into no log.
/// </summary>
public sealed class OwnWindows
{
    private static readonly TimeSpan LookLimit = TimeSpan.FromSeconds(5);
    private const int MaxElements = 2000;

    private readonly WindowPresses _presses;
    private readonly Func<string, string?> _executable;
    private readonly OwnWindowCalls _calls;
    private readonly ConcurrentDictionary<string, OwnPlace> _places = new(StringComparer.Ordinal);

    /// <param name="executable">Where the program of a plugin is installed, by the plugin's id.</param>
    public OwnWindows(SimSourceKind kind, WindowPresses presses, Func<string, string?> executable) : this(kind, presses, executable, null) { }

    internal OwnWindows(SimSourceKind kind, WindowPresses presses, Func<string, string?> executable, OwnWindowCalls? calls)
    {
        if (kind != SimSourceKind.Real) throw new InvalidOperationException("Only a real run may read or press in a window.");
        (_presses, _executable, _calls) = (presses, executable, calls ?? RealCalls);
    }

    internal static OwnWindowCalls RealCalls { get; } = new(ToolProcess.PathOf, ToolProcess.Higher, (_, off) => off, () => { }, _ => { }, WindowShown.Behind);

    // The private use area: a program may give a button without a word nothing, or one letter of an icon font.
    private static bool Nameless(string name) => name is "" or [>= '\uE000' and <= '\uF8FF'];

    /// <param name="onlyOne">The control whose view holds the button, declared as the only button there.</param>
    internal static string? ControlOf(OwnWindow declared, string name, bool header, string? onlyOne) =>
        declared.Controls.FirstOrDefault(c => c.Name == name)?.Key ?? (Nameless(name) && !header ? onlyOne : null);

    /// <summary>The service of this type for this plugin alone; null for one that is not from here. Reading does not lead to pressing.</summary>
    public IHostService? For(PluginManifest plugin, Type service)
    {
        if (service != typeof(IOwnWindowReader) && service != typeof(IOwnWindowPresser)) return null;
        if (plugin is not { Program: { } program, Window: { } window }) return null;
        var place = _places.GetOrAdd(plugin.Id, id => new(this, id, program.Process, window));
        return service == typeof(IOwnWindowReader) ? new Reader(place) : new Presser(place);
    }

    /// <summary>Brings back the one window of this plugin's program, where that is minimised. A plugin can't ask for it.</summary>
    /// <param name="may">Asked last, right before it.</param>
    public Task<bool> ShowAsync(string plugin, Func<bool> may, CancellationToken ct) =>
        _places.TryGetValue(plugin, out var place) ? place.ShowAsync(may, ct) : Task.FromResult(false);

    private sealed class Reader(OwnPlace place) : IOwnWindowReader
    {
        public Task<Answer<WindowSeen>> ReadAsync(CancellationToken ct) => place.ReadAsync(ct);
    }

    private sealed class Presser(OwnPlace place) : IOwnWindowPresser
    {
        public Task<Answer<bool>> PressAsync(int press, Func<WindowSeen, TrackerLook> look, CancellationToken ct) => place.PressAsync(press, look, ct);
    }

    private sealed record Seen(WindowSeen Told, nint Window = 0, int Process = 0,
        IReadOnlyList<(WindowElement Told, AutomationElement Element)>? Known = null, AutomationElement? Field = null)
    {
        public static implicit operator Seen(WindowReach reach) => new(new WindowSeen(reach));
    }

    /// <summary>One plugin's program and its window.</summary>
    private sealed class OwnPlace(OwnWindows of, string plugin, string processName, OwnWindow declared)
    {
        private readonly OwnWindowCalls _calls = of._calls;
        private readonly object _gate = new();
        /// <summary>The call into the window under way. While one hangs, no other is made.</summary>
        private Task _running = Task.CompletedTask;

        public async Task<Answer<WindowSeen>> ReadAsync(CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var none = Answer.Of(new WindowSeen(WindowReach.CantRead));
            try { return Run(() => Read().Told) is { } reading ? Answer.Of(await reading.WaitAsync(LookLimit, ct)) : none; }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception) { return none; }
        }

        public async Task<Answer<bool>> PressAsync(int number, Func<WindowSeen, TrackerLook> look, CancellationToken ct)
        {
            // Only the press the core decided on, and only for the plugin it asked.
            if (of._presses.UnderWay is not { } way || way.Number != number || way.Plugin != plugin) return Answer.CantTell<bool>("no press is under way");
            try
            {
                if (Run(() => Press(way, look)) is { } pressing) return await pressing.WaitAsync(ct) ? Answer.Of(true) : Answer.CantTell<bool>("not pressed");
                way.Not("busy");
                return Answer.CantTell<bool>("busy");
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception)
            {
                way.Not("failed");
                return Answer.CantTell<bool>("failed");
            }
        }

        public async Task<bool> ShowAsync(Func<bool> may, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            // Given up for its time it must not come later, when the aircraft may be elsewhere.
            var over = false;
            try { return Run(() => Show(() => !Volatile.Read(ref over) && may())) is { } showing && await showing.WaitAsync(LookLimit, ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception) { return false; }
            finally { Volatile.Write(ref over, true); }
        }

        /// <summary>
        /// Only the one window there is, and only while it is minimised. One the program took off the screen itself is left: which of its
        /// unseen windows that is, Windows does not say.
        /// </summary>
        private bool Show(Func<bool> may)
        {
            var shown = false;
            Found((program, _, listed, asking) =>
            {
                if (asking || listed is not [var window] || !ToolProcess.Minimised(window) || ToolProcess.ProcessOf(window) != program.Id || !may()) return WindowReach.TrayOnly;
                _calls.Show(window);
                shown = !ToolProcess.Minimised(window);
                return WindowReach.TrayOnly;
            });
            return shown;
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

        private bool Press(WindowPress way, Func<WindowSeen, TrackerLook> look)
        {
            bool Not(string why)
            {
                way.Not(why);
                return false;
            }
            var now = Read();
            // The plugin says what it sees, and the core compares: with anything else than it decided on nothing is pressed.
            if (now.Told.Reach != WindowReach.Open || !way.Holds(now.Told.Window, look(now.Told))) return Not("changed");
            // The core's button, declared for this very step.
            if (declared.Controls.FirstOrDefault(c => c.Key == way.Control) is not { } control || !control.For.Contains(way.Step)) return Not("unproven");
            var found = now.Known!.Where(b => b.Told.Control == control.Key).ToList();
            if (control.OnlyIn is { } view && now.Told.Elements.Count(e => e.Class == view) != 1) return Not("control");
            if (found is not [({ Enabled: true, Shown: true }, var button)]) return Not("control");
            // Read live, not from the look.
            if (!button.Current.IsEnabled || !button.TryGetCurrentPattern(InvokePattern.Pattern, out var pattern)) return Not("control");
            if (ToolProcess.ProcessOf(now.Window) != now.Process) return Not("changed");
            _calls.BeforePress();
            // The look took a while: what is cheap to ask is asked again.
            if (!StillSo(control, now, button)) return Not("changed");
            // The core's own conditions last. From here on it may be pressed.
            if (!way.GoesOut()) return false;
            ((InvokePattern)pattern).Invoke();
            way.Made();
            return true;
        }

        /// <summary>
        /// The same window, alone and not asking, the button still itself and, where it is declared so, the field still empty. A
        /// change within these few calls can't be seen.
        /// </summary>
        private bool StillSo(OwnControl control, Seen seen, AutomationElement button)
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
                return !control.FieldEmpty || (seen.Field is { } field && Empty(field) == true);
            }
            // The program or an element of it is gone.
            catch (Exception) { return false; }
        }

        /// <summary>The button is still the one the look found: by its name, or alone in the one view of its class.</summary>
        private bool Located(OwnControl control, Seen seen, AutomationElement button, string name)
        {
            if (control.Name is { } its) return its == name;
            if (!Nameless(name)) return false;
            var walker = TreeWalker.ControlViewWalker;
            AutomationElement? holder = null;
            var holders = 0;
            for (var up = walker.GetParent(button); up is not null && up.Current.NativeWindowHandle != (int)seen.Window; up = walker.GetParent(up))
            {
                var cls = up.Current.ClassName;
                if (cls == declared.Header) return false;
                if (cls == control.OnlyIn) (holder, holders) = (up, holders + 1);
            }
            if (holders != 1 || holder is null) return false;
            // Asked of that one element, never from the root.
            return holder.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button)).Count == 1;
        }

        /// <summary>Only whether the field is empty; the text goes no further.</summary>
        private static bool? Empty(AutomationElement field) => field.TryGetCurrentPattern(ValuePattern.Pattern, out var value)
            ? ((ValuePattern)value).Current.Value.Length == 0 : null;

        private Seen Read() => Found((program, its, listed, asking) =>
        {
            var windows = listed.Where(w => !ToolProcess.Minimised(w)).ToList();
            if (windows.Count == 0) return WindowReach.TrayOnly;
            if (ToolProcess.MadeAt(its) is not { } made) return WindowReach.CantRead;
            var (elements, known, field) = Elements(windows[0]);
            return new(new(WindowReach.Open) { Window = $"{made:x}-{windows[0]:x}", Asks = asking || windows.Count > 1, Elements = elements },
                windows[0], program.Id, known, field);
        });

        /// <summary>Finds the one program at the right path and goes on with its visible windows, whether one of them asks, and its handle held.</summary>
        private Seen Found(Func<Process, SafeProcessHandle, IReadOnlyList<nint>, bool, Seen> then)
        {
            var executable = of._executable(plugin);
            var processes = Process.GetProcessesByName(processName);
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
                        return WindowReach.CantRead;
                    }
                    if (ToolProcess.Ended(handle)) continue;
                    if (_calls.PathOf(handle) is not { } path) return WindowReach.CantRead;
                    if (executable is null) return WindowReach.NoPath;
                    if (ToolProcess.SamePath(path, executable)) here.Add((process, handle));
                    else elsewhere = true;
                }
                if (here.Count == 0) return elsewhere ? WindowReach.OtherPlace : WindowReach.NotRunning;
                if (here.Count > 1) return WindowReach.SeveralPrograms;
                var (program, its) = here[0];
                if (_calls.Higher(its) != false) return WindowReach.Elevated;

                var (listed, asking) = ToolProcess.Windows(program, ToolProcess.ProcessOf);
                return then(program, its, listed, asking);
            }
            finally
            {
                foreach (var handle in held) handle.Dispose();
                foreach (var process in processes) process.Dispose();
            }
        }

        private bool IsDeclared(string text) => declared.Texts.Any(t => t.Begins ? text.StartsWith(t.Text, StringComparison.Ordinal) : text.Trim() == t.Text);

        /// <summary>What the checked window holds, without its title and menu bars.</summary>
        private (ImmutableList<WindowElement>, IReadOnlyList<(WindowElement, AutomationElement)>, AutomationElement?) Elements(nint window)
        {
            var seen = ImmutableList.CreateBuilder<WindowElement>();
            List<(WindowElement, AutomationElement)> known = [];
            List<AutomationElement> fields = [];
            var walker = TreeWalker.ControlViewWalker;
            // With each: the place of the one that holds it, whether it stands in the header, and the control whose only button it would be.
            var next = new Stack<(AutomationElement Element, int In, bool Header, string? OnlyOne)>();
            void Children(AutomationElement of, int place, bool header, string? onlyOne)
            {
                for (var child = walker.GetFirstChild(of); child is not null; child = walker.GetNextSibling(child))
                {
                    next.Push((child, place, header, onlyOne));
                    if (next.Count > MaxElements) throw new InvalidOperationException("The window holds too much.");
                }
            }
            bool Shown(string name, AutomationElement.AutomationElementInformation now)
            {
                _calls.Asks("offscreen");
                return !_calls.Offscreen(name, now.IsOffscreen);
            }
            Children(AutomationElement.FromHandle(window), -1, false, null);
            for (var taken = 0; next.TryPop(out var entry); taken++)
            {
                if (taken > MaxElements) throw new InvalidOperationException("The window holds too much.");
                var (element, place, header, onlyOne) = entry;
                var now = element.Current;
                _calls.Asks("type");
                var kind = now.ControlType;
                if (kind == ControlType.TitleBar || kind == ControlType.MenuBar) continue;
                _calls.Asks("name");
                var name = now.Name ?? "";
                if (kind == ControlType.Button)
                {
                    var control = ControlOf(declared, name, header, onlyOne);
                    var button = new WindowElement(ElementKind.Button, name, "", place) { Control = control };
                    // Each is a call into the program, so only what is declared is asked: its lists are long.
                    if (control is not null)
                    {
                        _calls.Asks("enabled");
                        var enabled = now.IsEnabled;
                        button = button with { Enabled = enabled, Shown = enabled ? Shown(name, now) : null };
                        known.Add((button, element));
                    }
                    seen.Add(button);
                    continue;
                }
                if (kind == ControlType.Edit)
                {
                    fields.Add(element);
                    seen.Add(new(ElementKind.Field, "", "", place) { Empty = Empty(element) });
                    continue;
                }
                var text = kind == ControlType.Text;
                _calls.Asks("class");
                var cls = now.ClassName ?? "";
                seen.Add(new(text ? ElementKind.Text : kind == ControlType.List ? ElementKind.List : ElementKind.Other, text ? name : "", cls, place,
                    Shown: text && IsDeclared(name) ? Shown(name, now) : null));
                Children(element, seen.Count - 1, header || (declared.Header is not null && cls == declared.Header),
                    declared.Controls.FirstOrDefault(c => c.OnlyIn is not null && c.OnlyIn == cls)?.Key ?? onlyOne);
            }
            return (seen.ToImmutable(), known, fields is [var one] ? one : null);
        }
    }
}
