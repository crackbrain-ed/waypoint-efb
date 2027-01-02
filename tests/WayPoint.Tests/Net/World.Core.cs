using WayPoint.App;
using WayPoint.Core.Notifications;
using WayPoint.Core.Setup;
using WayPoint.Core.Updates;

namespace WayPoint.Tests.Net;

/// <summary>
/// The world as one core meets it, and all it does there goes into the ledger by its name. Two cores share the world, but not their
/// windows, their place in the tracker's log, or what they listen to.
/// </summary>
internal sealed class CoreSeat(World world, string name)
{
    public string Name { get; } = name;
    public PageStand Pages { get; } = new(world, name);
    public WebStand Web { get; } = new(world, name);
    public TrackerHand Tracker { get; } = new(world, name);
    public ClientHand Client { get; } = new(world, name);
    public ProgramHand Programs { get; } = new(world, name);
    public PcHand Pc { get; } = new(world, name);
    public HandSeat Hand { get; } = new(world);
    public SimStand Sim => world.Sim;
    public LoaderStand Loader => world.Loader;

    /// <summary>The core ended: its windows go with it, and what it left under way in the world goes on.</summary>
    public void End()
    {
        Pages.CloseAll();
        world.Left(this);
    }
}

/// <summary>The mark of this world's cores: never the one of the PC.</summary>
internal sealed class HandSeat(World world) : IHandMark
{
    public Func<bool, Task<bool>>? Asked { get; set; }
    public bool Free { get { lock (world.Gate) return world.Hand is null; } }
    public bool Take() { lock (world.Gate) return (world.Hand ??= this) == this; }
    public void Give() { lock (world.Gate) if (world.Hand == this) world.Hand = null; }
    public async Task<HandAnswer> AskAsync(CancellationToken ct) => (world.Hand?.Asked is not { } asked || await asked(false)) && Take() ? HandAnswer.Taken : HandAnswer.Busy;
    public void AskBack() => _ = world.Hand?.Asked?.Invoke(true);
    public void Dispose() => Give();
}

/// <summary>Where one core tells or shows the pilot something.</summary>
internal sealed class PcHand(World world, string core) : IToastSender, ICardSender, IUpdateSource, IUrlOpener
{
    public const string Newer = "99.0.0";

    public Func<AirlineSite?> Airline { get; set; } = () => null;

    public void Open(Uri address) => world.Ledger.Add(core, Act.Browser, "pc", address.AbsoluteUri);

    public bool OpenClicked(Uri address)
    {
        Open(address);
        return true;
    }

    bool IToastSender.Show(Toast toast)
    {
        world.Ledger.Add(core, Act.Notify, "pc", toast.ToString());
        return true;
    }

    void IToastSender.Hide(string tag) { }
    void ICardSender.Show(SimCard card) => world.Ledger.Add(core, Act.Card, "pc", card.ToString());
    void ICardSender.Hide(string tag) { }

    public bool Installed => true;
    public Task<string?> FindAsync(CancellationToken ct) => Task.FromResult(world.Is("waypoint", "updateReady") ? Newer : null);
    public Task DownloadAsync(Action<bool> moved, CancellationToken ct) => Task.CompletedTask;
    public void Apply() => world.Ledger.Add(core, Act.Update, "pc", Newer);
}
