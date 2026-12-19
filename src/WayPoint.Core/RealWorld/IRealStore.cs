using WayPoint.Core.Recording;

namespace WayPoint.Core.RealWorld;

/// <summary>
/// How side work reaches the flight store: one piece of work at a time, on the session's thread. A store that is closed
/// answers <see cref="RealReason.StoreUnavailable"/>; nothing is thrown.
/// </summary>
public interface IRealStore
{
    Task<RealRead<T>> Use<T>(Func<IFlightStore, T> work);
}

/// <summary>For tests and for code already on the session's thread: runs the work on the store at hand.</summary>
public sealed class DirectRealStore(IFlightStore store, TimeProvider? clock = null) : IRealStore
{
    public Task<RealRead<T>> Use<T>(Func<IFlightStore, T> work)
    {
        try { return Task.FromResult<RealRead<T>>(new RealRead<T>.Got(work(store), (clock ?? TimeProvider.System).GetUtcNow())); }
        catch (StoreException) { return Task.FromResult<RealRead<T>>(new RealRead<T>.NoAnswer(RealReason.StoreUnavailable)); }
    }
}
