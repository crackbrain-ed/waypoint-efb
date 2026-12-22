using System.Collections.Immutable;

namespace WayPoint.Core.Plugins.Contracts;

/// <summary>
/// A button in the window of the plugin's own program. It is found by its whole <see cref="Name"/>, or as the only button of
/// the one element of the class <see cref="OnlyIn"/>, and never in another way.
/// </summary>
/// <param name="Key">What the plugin calls it.</param>
/// <param name="For">What it may be pressed for; empty for one that is only looked at.</param>
public sealed record OwnControl(string Key, ImmutableList<TrackerStep> For)
{
    public string? Name { get; init; }
    public string? OnlyIn { get; init; }

    /// <summary>It is pressed only while the window holds one text field and that is empty.</summary>
    public bool FieldEmpty { get; init; }
}

/// <summary>A text of the window, whole but for spaces around it.</summary>
/// <param name="Begins">It is enough that the window's text begins with it.</param>
public sealed record OwnText(string Text, bool Begins = false);

/// <summary>For <see cref="Capability.WindowRead"/> and <see cref="Capability.WindowPress"/>: the buttons wayPoint may know in the window of <see cref="PluginManifest.Program"/>.</summary>
public sealed record OwnWindow(ImmutableList<OwnControl> Controls)
{
    /// <summary>The texts of which <see cref="WindowElement.Shown"/> is asked. Every other is given without it.</summary>
    public ImmutableList<OwnText> Texts { get; init; } = [];

    /// <summary>The class of the element whose nameless buttons are never one of <see cref="OwnControl.OnlyIn"/>.</summary>
    public string? Header { get; init; }
}

/// <summary>How far the program's window can be read.</summary>
public enum WindowReach { Open, NotRunning, TrayOnly, OtherPlace, NoPath, CantRead, Elevated, SeveralPrograms }

public enum ElementKind { Other, Button, Text, List, Field }

/// <summary>One element of the window. What a field holds is not given, only whether it is empty.</summary>
/// <param name="Name">Of a button or a text: text from outside, which may hold names.</param>
/// <param name="Class">Not given for a button and a field.</param>
/// <param name="In">The place in the list of the element that holds it, always before it; -1 for the window itself.</param>
/// <param name="Enabled">Of a declared control; null for every other element, which is not asked.</param>
/// <param name="Shown">On the screen. Of a declared control that is enabled and of a declared text; null where it is not asked.</param>
public sealed record WindowElement(ElementKind Kind, string Name, string Class, int In, bool? Enabled = null, bool? Shown = null)
{
    /// <summary>The declared control this button is; null for every other.</summary>
    public string? Control { get; init; }
    /// <summary>Of a field; null when it can't be told.</summary>
    public bool? Empty { get; init; }

    /// <summary>The text is not written anywhere by mistake.</summary>
    public override string ToString() => $"{Kind}";
}

/// <summary>One look at the window. With any other reach than open there is nothing else.</summary>
public sealed record WindowSeen(WindowReach Reach)
{
    /// <summary>Opaque: this window of this run of the program.</summary>
    public string? Window { get; init; }
    /// <summary>There is a second window, or one that asks something.</summary>
    public bool Asks { get; init; }
    public ImmutableList<WindowElement> Elements { get; init; } = [];
}

/// <summary><c>window.read</c>: the window of the plugin's own program. Nothing is shown, moved or typed.</summary>
public interface IOwnWindowReader : IHostService
{
    /// <summary>A window that does not answer in a few seconds has the reach "can't read".</summary>
    Task<Answer<WindowSeen>> ReadAsync(CancellationToken ct);
}

/// <summary><c>window.press</c>: a press on a declared control in the window of the plugin's own program, with the button's own action.</summary>
public interface IOwnWindowPresser : IHostService
{
    /// <summary>
    /// The press of the action under way, once at most. The window is read again. The core compares what it comes to with the look it
    /// decided on, presses the button of that look and no other, and asks itself once more right before it. The answer is true once it is made. "Can't tell" says nothing of whether it was: the core knows that by itself.
    /// </summary>
    /// <param name="press">The number the action was given. That of an action that is over presses nothing.</param>
    /// <param name="look">What the window comes to now, as <see cref="IFlightTracker.LookAsync"/> says it. It reads and answers at once.</param>
    Task<Answer<bool>> PressAsync(int press, Func<WindowSeen, TrackerLook> look, CancellationToken ct);
}
