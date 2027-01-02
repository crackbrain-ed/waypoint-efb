using WayPoint.Core.Network;
using WayPoint.Core.Recording;

namespace WayPoint.Core.Session;

/// <summary>The imported sessions of this source: kept apart from the flights, and never mixed between sources.</summary>
public sealed partial class FlightSession
{
    public (CommandResult Result, IReadOnlyList<ImportedSession> Sessions) Imported()
    {
        try { return (CommandResult.Ok, _recorder.Store.LoadImported(_source)); }
        catch (StoreException) { return (CommandResult.StoreUnavailable, []); }
    }

    /// <param name="network">The name of the network they were read from, which is kept with them.</param>
    public (CommandResult Result, int Added) BringIn(string network, IReadOnlyList<HistorySession> sessions, DateTimeOffset now)
    {
        _logbookVersion++;
        try { return (CommandResult.Ok, _recorder.Store.SaveImported(_source, network, sessions, now)); }
        catch (StoreException) { return (CommandResult.StoreUnavailable, 0); }
    }

    public (CommandResult Result, int Removed) RemoveImported()
    {
        _logbookVersion++;
        try { return (CommandResult.Ok, _recorder.Store.RemoveImported(_source)); }
        catch (StoreException) { return (CommandResult.StoreUnavailable, 0); }
    }
}
