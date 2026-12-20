using System.Text.Json.Serialization;

namespace WayPoint.Core.Starting;

/// <summary>What the page is told about the programs wayPoint starts for the flight. Ids, names and reasons only.</summary>
/// <param name="Live">Something is still to be started or waited for.</param>
/// <param name="CoversSim">The run speaks for the sim, so the page does not ask to start it.</param>
/// <param name="Held">Nothing is started until the flight's booking, plan and filing are seen.</param>
public sealed record StartingView(bool Live, bool CoversSim, IReadOnlyList<StartingToolView> Tools, bool Held = false)
{
    /// <summary>What a held run waits for: booking, plan or filing.</summary>
    public string? HeldFor { get; init; }

    /// <summary>The pilot left that step out: only their word starts the run.</summary>
    public bool Skipped { get; init; }

    /// <summary>
    /// How MSFS stands for the programs that start after it: waiting; notReady, its time is over; closed, it ran and is
    /// gone. Null while no program waits for it.
    /// </summary>
    public string? Sim { get; init; }

    /// <summary>The name of the first program that waits for MSFS, with <see cref="Sim"/>.</summary>
    public string? Next { get; init; }

    /// <summary>
    /// How many of the programs that should run were seen running, and how many should. Switched off in Flows and closed by
    /// the pilot are not among them.
    /// </summary>
    public int Up { get; init; }
    public int Of { get; init; }

    /// <summary>The ids that should run, don't, and that wayPoint is not at.</summary>
    public IReadOnlyList<string> Missing { get; init; } = [];

    /// <summary>"Start the rest" can be pressed.</summary>
    public bool CanRest { get; init; }

    /// <summary>How many the pilot closed the ask of, and how many are switched off in Flows.</summary>
    public int Closed { get; init; }
    public int LeftOut { get; init; }
}

/// <param name="State">waiting, starting, running, wasRunning, withSim, didntStart, cantTell or left.</param>
/// <param name="Name">The app's name; null for a tool, which the page names itself.</param>
/// <param name="HasOptions">An app with start options: it reads as started, as it may have done its work and ended.</param>
public sealed record StartingToolView(string Id, string State, string? Why, string? Name = null, bool AfterSim = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool HasOptions = false);
