using WayPoint.Core.Setup;

namespace WayPoint.Core.Starting;

/// <summary>The times of starting the tools. They run on real time, never the replay's.</summary>
public static class StartingRules
{
    /// <summary>How long a program is waited for, and how long it holds the one after it.</summary>
    public static TimeSpan Wait(string? tool) => TimeSpan.FromSeconds(tool == ProgramList.Sim ? 180 : 30);

    /// <summary>How long MSFS may take to be ready, counted from its start.</summary>
    public static readonly TimeSpan SimReady = TimeSpan.FromMinutes(15);

    /// <summary>MSFS counts as closed once it was missing in this many looks in a row.</summary>
    public const int SimGoneLooks = 2;

    /// <summary>How often the programs are looked for while the run works.</summary>
    public static readonly TimeSpan LiveEvery = TimeSpan.FromSeconds(1);

    /// <summary>And while only asks are open.</summary>
    public static readonly TimeSpan OpenAskEvery = TimeSpan.FromSeconds(5);

    /// <summary>The looks, 5 s apart, in which a started app is expected under its own path. A launcher never is.</summary>
    public const int PathLooks = 6;
}
