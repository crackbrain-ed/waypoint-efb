namespace WayPoint.Core.Pages;

/// <summary>The titles of wayPoint's page windows: each says what the window is for, so it never looks like a stranger's.</summary>
public static class PageTitles
{
    public const string ChooseAirline = "Choose your airline · wayPoint";
    /// <param name="site">What sentences call the airline's site.</param>
    public static string Notices(string site) => $"NOTAMs at {site} · wayPoint";
}
