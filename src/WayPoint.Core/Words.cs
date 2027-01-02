namespace WayPoint.Core;

/// <summary>The sentences that several answers say word for word. Each stands here once; one that a single place says stays there.</summary>
public static class Words
{
    public const string FlightFileUnread = "Your flights file was not read.";
    public const string SetupNotSaved = "wayPoint can't save your setup. Nothing was changed.";
    public const string DamagedNotCopied = "wayPoint can't save your setup: it can't keep your damaged settings file. Nothing was changed. Check for a full disk or a write-protected file, then try again.";
    public const string NotUnderstood = "wayPoint didn't understand that. Nothing was changed.";
    public const string NoWindow = "wayPoint can't open its own window on this PC.";

    // The page looks for "goes on by itself": it adds how the ask ends where that is not said.
    public static string SignedOut(string site, string then = "goes on by itself") => $"You're signed out of {site}. Once you are signed in, wayPoint {then}.";
    public static string SecurityCheck(string site, string then = "goes on by itself") => $"{site} asks for a security check. Once it is done, wayPoint {then}.";
    public const string OpenNotices = "Open the NOTAMs";
    /// <param name="count">Null when it is not known.</param>
    public static string NoticesFirst(string site, int? count, string then = "goes on by itself") =>
        $"{site} has {(count is > 0 and var n ? n == 1 ? "1 NOTAM" : $"{n} NOTAMs" : "NOTAMs")} you must read first. Read {(count == 1 ? "it" : "them")} there. wayPoint {then}.";
}
