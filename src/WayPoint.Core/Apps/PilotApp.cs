namespace WayPoint.Core.Apps;

/// <summary>An app the pilot switched on at least once, as settings.json keeps it.</summary>
/// <param name="Path">It can hold the Windows user name, so it is never put in a view, a snapshot or a log.</param>
/// <param name="Sha256">The file the pilot approved.</param>
/// <param name="Close">Close after the flight.</param>
public sealed record PilotApp(string Id, string Name, string Path, string Sha256, bool On, AppMoment Moment, bool Close);
