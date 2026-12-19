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
}

/// <param name="State">waiting, starting, running, wasRunning, withSim, didntStart, cantTell or left.</param>
/// <param name="Name">The app's name; null for a tool, which the page names itself.</param>
public sealed record StartingToolView(string Id, string State, string? Why, string? Name = null, bool AfterSim = false);
