namespace WayPoint.Core.Apps;

/// <summary>An app the pilot switched on at least once, as settings.json keeps it.</summary>
/// <param name="Path">It can hold the Windows user name, so it is never put in a view, a snapshot or a log.</param>
/// <param name="Sha256">The file the pilot approved.</param>
/// <param name="Close">Close after the flight.</param>
/// <param name="Options">The words the program gets after its name; empty for most. They can hold a name or a key, so they are shown on the PC alone and never put in a snapshot, a flight file or a log.</param>
/// <param name="Project">Its project on GitHub as "owner/name", empty for none. Shown on the PC alone, and in no snapshot, flight file or log.</param>
public sealed record PilotApp(string Id, string Name, string Path, string Sha256, bool On, AppMoment Moment, bool Close, string Options = "", string Project = "")
{
    /// <summary>The id alone, so that no line of text ever carries the path, the options or the project.</summary>
    public override string ToString() => Id;
}

/// <summary>The start options of an app the pilot added.</summary>
public static class StartOptions
{
    public const int MaxLength = 200;

    /// <summary>Said wherever they are refused. It never quotes them.</summary>
    public const string Refused = "Start options can have up to 200 characters, on one line.";

    /// <summary>As they are kept and passed on, without the blanks at both ends; null when they are refused.</summary>
    public static string? Parse(string? typed)
    {
        // The two separators are line breaks as well, though not control characters.
        if ((typed ?? "").Any(c => char.IsControl(c) || c is '\u2028' or '\u2029')) return null;
        var value = (typed ?? "").Trim();
        return value.Length <= MaxLength ? value : null;
    }

    /// <summary>
    /// What an app is started with, as the settings have it now; null when that is refused, as the file can be changed by
    /// hand. An app wayPoint knows has none, whatever the file says.
    /// </summary>
    public static string? Of(PilotApp app, KnownApps known) => known.Find(app.Id) is null ? Parse(app.Options) : "";
}
