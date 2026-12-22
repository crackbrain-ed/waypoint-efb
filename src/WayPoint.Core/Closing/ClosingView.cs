namespace WayPoint.Core.Closing;

/// <summary>What the page says about closing the tools. It carries ids and reasons only.</summary>
/// <param name="State">countdown, held, closing, left or flightCantTell.</param>
/// <param name="Round">Which exit of the sim; "Keep them open" sends it back.</param>
public sealed record ClosingView(string State, int Round, int? SecondsLeft, IReadOnlyList<ClosingToolView> Tools);

/// <param name="State">closing, waiting or leftOpen.</param>
public sealed record ClosingToolView(string Id, string State, string? Why)
{
    /// <summary>An app of the pilot's, not a tool: its id is not on the <see cref="Setup.ProgramList"/>.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool App { get; init; }

    /// <summary>The app's name; tools are named by the page.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Name { get; init; }
}
