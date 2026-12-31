using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Sim;

/// <summary>A variable a plugin declared, under the key a sample carries its value by.</summary>
/// <param name="Key">"plugin.key"</param>
public sealed record DeclaredVariable(string Key, PluginVariable Variable)
{
    public static string KeyOf(string plugin, string variable) => $"{plugin}.{variable}";

    /// <summary>It goes with the aircraft: a flight load ends its value, and an old value is not read.</summary>
    public bool OfAircraft { get; init; }

    /// <summary>What it reads when the parking brake is set, where that counts on every aircraft; else null.</summary>
    public double? SetsBrakeAt { get; init; }
}

/// <param name="Unit">Null for a text.</param>
/// <param name="EveryFrame">Else once a second.</param>
public sealed record SimRequest(string Name, string? Unit, bool EveryFrame);

/// <summary>
/// All that is asked of the sim: the stock variables, then the declared ones. A link asks for each under its place in the
/// list and hands back what came under that number; whose it is, is known here alone.
/// </summary>
public sealed class SimReadList(IReadOnlyList<DeclaredVariable> declared)
{
    public IReadOnlyList<DeclaredVariable> Declared { get; } = declared;

    public IReadOnlyList<SimRequest> All { get; } =
        [.. SimVariables.All.Select(v => new SimRequest(v.Name, v.Unit, v.Peak)), .. declared.Select(v => new SimRequest(v.Variable.Name, v.Variable.Unit, false))];

    /// <summary>
    /// The list in the order to ask in: the declared ones first, then the optional ones. The sim answers in that order, and
    /// the last one a round waits for ends it, so what no round waits for goes with the sample of its own second.
    /// </summary>
    public IEnumerable<(int Number, SimRequest Variable)> ToAsk =>
        All.Index().OrderBy(v => v.Index >= SimVariables.All.Count ? 0 : SimVariables.All[v.Index].Optional ? 1 : 2);

    public SimLinkMessage Value(int number, double value) =>
        Own(number) is { } own ? new LinkDeclared(own.Key, value) : new LinkValue(SimVariables.All[number].Field, value);

    public SimLinkMessage Text(int number, string? text) => new LinkText(SimVariables.All[number].Field, text);

    public SimLinkMessage Rejected(int number) =>
        Own(number) is { } own ? new LinkDeclaredRejected(own.Key) : new LinkRejected(SimVariables.All[number].Field);

    private DeclaredVariable? Own(int number) => number < SimVariables.All.Count ? null : Declared[number - SimVariables.All.Count];
}
