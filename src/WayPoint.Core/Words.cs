namespace WayPoint.Core;

/// <summary>The sentences that several answers say word for word. Each stands here once; one that a single place says stays there.</summary>
public static class Words
{
    public const string FlightFileUnread = "wayPoint can't read the flight file.";
    public const string SetupNotSaved = "wayPoint can't save your setup. Nothing was changed.";
    public const string NotUnderstood = "wayPoint didn't understand that. Nothing was changed.";
    public const string NoWindow = "wayPoint can't open its own window on this PC.";

    // The page looks for "goes on by itself": it adds how the ask ends where that is not said.
    public static string SignedOut(string site, string then = "goes on by itself") => $"You're signed out of {site}. Once you are signed in, wayPoint {then}.";
    public static string SecurityCheck(string site, string then = "goes on by itself") => $"{site} asks for a security check. Once it is done, wayPoint {then}.";
}
