namespace WayPoint.Core.Closing;

/// <summary>What the page says about closing the tools. It carries ids and reasons only.</summary>
/// <param name="State">countdown, held, asks, closing, left or flightCantTell.</param>
/// <param name="Round">Which exit of the sim; "Keep them open" sends it back.</param>
public sealed record ClosingView(string State, int Round, int? SecondsLeft, IReadOnlyList<ClosingToolView> Tools)
{
    /// <summary>In the countdown, and beside "asks": the apps last seen to run as administrator. Absent when none was; one that is not known is not in it.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<AdministratorView>? Administrator { get; init; }

    /// <summary>Beside "asks": what "Stop for tonight" left.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ClosingStays? Stays { get; init; }
}

/// <param name="Name">The name of an app of the pilot's; tools are named by the page.</param>
public sealed record AdministratorView(
    string Id, [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? Name = null)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public bool App { get; init; }
}

/// <param name="Booking">A booking is known and stays.</param>
/// <param name="FlightPlan">The network was seen to hold the flight plan.</param>
/// <param name="Disconnects">Closing the apps ends the client's connection, or may.</param>
public sealed record ClosingStays(bool Booking, bool FlightPlan, bool Disconnects);

/// <param name="State">closing, waiting or leftOpen.</param>
public sealed record ClosingToolView(string Id, string State, string? Why)
{
    /// <summary>An app of the pilot's, not a tool: its id is not on the <see cref="Setup.ProgramList"/>.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool App { get; init; }

    /// <summary>Left open, and seen to run as administrator right before it was asked; absent otherwise.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Administrator { get; init; }

    /// <summary>The app's name; tools are named by the page.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Name { get; init; }
}
