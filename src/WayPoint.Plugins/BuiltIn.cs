using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins;

/// <summary>The plugins this wayPoint was built with. A plugin comes with a new wayPoint and in no other way: nothing is looked for or loaded.</summary>
public static class BuiltIn
{
    /// <summary>In the order the pilot sees them in, group by group.</summary>
    public static IReadOnlyList<Func<IPlugin>> All { get; } =
    [
        () => new Vamsys.VamsysPlugin(), () => new SimBrief.SimBriefPlugin(), () => new Vatsim.VatsimPlugin(),
        () => new RealFlights.Fr24Plugin(), () => new RealFlights.AdsbLolPlugin(),
        () => new Forecast.ForecastPlugin(), () => new Charts.ChartsPlugin(),
        () => new Gsx.GsxPlugin(), () => new Any2Gsx.Any2GsxPlugin(), () => new ActiveSky.ActiveSkyPlugin(),
        () => new VPilot.VPilotPlugin(), () => new Pegasus.PegasusPlugin(),
        .. Aircraft.Profiles.All,
    ];

    /// <summary>The apps that are only started and closed, as the text of their file.</summary>
    public static string KnownApps => BuiltInFile.Text(typeof(BuiltIn), "Apps/known-apps.json");

    /// <summary>How an app's version is read and compared, as the text of its file.</summary>
    public static string AppVersionWays => BuiltInFile.Text(typeof(BuiltIn), "Apps/app-version-ways.json");

    /// <summary>The products' names that a report may hold, one a line.</summary>
    public static string ReportWords => BuiltInFile.Text(typeof(BuiltIn), "Report/report-words.txt");

    /// <summary>What the two sources of real flights declare, also when one of them can't be used: how long an answer is kept doesn't depend on that.</summary>
    public static PluginManifest KeyedFlights => RealFlights.Fr24Plugin.Declared;
    public static PluginManifest FreeFlights => RealFlights.AdsbLolPlugin.Declared;
}
