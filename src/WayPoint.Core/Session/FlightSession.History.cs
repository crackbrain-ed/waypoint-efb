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

    public (CommandResult Result, int Added) BringIn(IReadOnlyList<HistorySession> sessions, DateTimeOffset now)
    {
        try { return (CommandResult.Ok, _recorder.Store.SaveImported(_source, sessions, now)); }
        catch (StoreException) { return (CommandResult.StoreUnavailable, 0); }
    }

    public (CommandResult Result, int Removed) RemoveImported()
    {
        try { return (CommandResult.Ok, _recorder.Store.RemoveImported(_source)); }
        catch (StoreException) { return (CommandResult.StoreUnavailable, 0); }
    }
}
