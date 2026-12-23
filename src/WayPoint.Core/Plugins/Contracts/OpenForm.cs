namespace WayPoint.Core.Plugins.Contracts;

/// <summary>A page the core has open, for the one press that is under way.</summary>
public interface IOpenForm
{
    /// <summary>
    /// Hands the script its one press, once. When it is no longer wanted, was asked before or comes too late, nothing goes to the
    /// page and the answer is "can't tell". The command is the core's own, a value and never a part of the script. For a form it is
    /// <c>{"do":"press","origin":…,"values":{…}}</c>, with the origin its look gave for the document that was judged, and every
    /// value it showed by the field's name; an airline's presses say their own at the action. The script presses only where the
    /// page still holds exactly these.
    /// </summary>
    /// <returns>What the script returned, as JSON.</returns>
    Task<Answer<string>> PressAsync(CancellationToken ct);
}
