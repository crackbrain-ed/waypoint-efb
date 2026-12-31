namespace WayPoint.Core.Session;

/// <summary>Kept in the file by its number: a new one goes to the end. Open: MSFS was seen gone, and the round is not over.</summary>
public enum AppsAt { Open, Closed, KeptOpen }

/// <param name="Asked">The programs that were asked to close. Written before they are asked.</param>
public sealed record AppsKept(AppsAt Is, DateTimeOffset At, IReadOnlyList<string> Asked);

/// <param name="OnStand">Finished, and the pilot has not put it away.</param>
/// <param name="Apps">Null while MSFS has not closed since.</param>
public sealed record EndKept(bool OnStand, AppsKept? Apps = null);
