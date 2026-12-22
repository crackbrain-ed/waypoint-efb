namespace WayPoint.Tests;

/// <summary>The keys of the sites the program's own plugins sign in at.</summary>
internal static class SessionSite
{
    public const string SimBrief = "simbrief", Vamsys = "vamsys", Vatsim = "vatsim";
    public static readonly string[] All = [SimBrief, Vamsys, Vatsim];
}
