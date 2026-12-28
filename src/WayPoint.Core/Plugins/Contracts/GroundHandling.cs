namespace WayPoint.Core.Plugins.Contracts;

/// <summary>How far a service at the stand is.</summary>
public enum HandlingState
{
    NotCalled,
    /// <summary>It is not to be had here.</summary>
    NotAvailable,
    /// <summary>It was passed over.</summary>
    Bypassed,
    Called,
    Running,
    Done,
}

/// <summary>
/// What the ground handling said at one sample. A part that is not known is null, never a state and never an amount.
/// This contract grows only by parts that are empty by default, beside the ones that are there. So a plugin made before a
/// part came still works, and the part is not known from it. A change that an older plugin can't meet needs a new contract
/// number and a way for the old one.
/// </summary>
/// <param name="Refuel">The core measures the fuel on board from when this is called or running.</param>
public sealed record HandlingStatus(HandlingState? Refuel, HandlingState? Boarding)
{
    /// <summary>The passengers on board. A 0 counts only once the boarding was called.</summary>
    public int? Boarded { get; init; }

    /// <summary>1 to 100, while the boarding runs.</summary>
    public int? CargoPercent { get; init; }

    /// <summary>How far the catering is. Null when the plugin can't tell: that is not "not called".</summary>
    public HandlingState? Catering { get; init; }

    /// <summary>How far the pushback is. Null when the plugin can't tell: that is not "not called". From running to not called is an end too.</summary>
    public HandlingState? Pushback { get; init; }
}

/// <summary>
/// The program that refuels and boards the aircraft. It is read and never told anything. What was done stays done for the
/// flight, and what fuel counts as loaded: both are the core's rules.
/// </summary>
public interface IGroundHandling : IRole
{
    /// <summary>On the sim loop, at each sample: from the plugin's own variables and nothing else.</summary>
    Answer<HandlingStatus> Read(OwnValues own);
}
