using WayPoint.App;
using WayPoint.Core.Lock;

namespace WayPoint.Tests;

public class TrayMenuTests
{
    private static readonly string Pin = Pins.NewPin();

    private sealed class Asked(Func<Task<Confirmation>> answer) : IUserConfirmation
    {
        public List<string> Messages { get; } = [];
        public Task<Confirmation> AskAsync(string message)
        {
            Messages.Add(message);
            return answer();
        }
    }

    private sealed class Tray
    {
        public InMemoryPinStore Store { get; } = new();
        public PinLock Lock { get; }
        public List<string> Told { get; } = [];
        public List<string> Done { get; } = [];
        public TrayMenu Menu { get; }
        public Asked Ask { get; }

        public Tray(Func<Task<Confirmation>> answer, bool pin = true)
        {
            if (pin) { Store.Record = Pins.Cheap(Pin); Store.State = PinFile.Held; }
            Lock = new PinLock(Store, new ManualClock(), () => 0);
            Ask = new Asked(answer);
            Menu = new TrayMenu(Lock, Ask, Told.Add, () => Done.Add("open"), () => Done.Add("exit"));
        }

        public Tray(Confirmation answer, bool pin = true) : this(() => Task.FromResult(answer), pin) { }
    }

    [Fact]
    public void Lock_and_Remove_PIN_are_offered_only_while_a_PIN_is_set()
    {
        Assert.Equal(["Open", "Lock", "Remove PIN", "Exit"], new Tray(Confirmation.Confirmed).Menu.Items().Select(i => i.Text));
        Assert.Equal(["Open", "Exit"], new Tray(Confirmation.Confirmed, pin: false).Menu.Items().Select(i => i.Text));
    }

    [Fact]
    public async Task Open_and_Exit_go_to_their_actions_and_Lock_drops_every_token()
    {
        var tray = new Tray(Confirmation.Confirmed);
        var token = (await tray.Lock.UnlockAsync(Pin)).Token;
        Assert.True(tray.Lock.Allows(token));
        foreach (var (_, go) in tray.Menu.Items().Where(i => i.Text != "Remove PIN")) go();
        Assert.Equal(["open", "exit"], tray.Done);
        Assert.False(tray.Lock.Allows(token));
        Assert.True(tray.Lock.PinSet);
    }

    [Theory]
    [InlineData(Confirmation.Confirmed, "The PIN is removed.", false)]
    [InlineData(Confirmation.NotSetUp, "Windows Hello isn't set up, so the PIN was not removed. Set it up in Windows Settings and try again.", true)]
    [InlineData(Confirmation.Refused, "Windows didn't confirm it is you. The PIN was not removed.", true)]
    [InlineData(Confirmation.Unavailable, "Windows can't ask right now. The PIN was not removed.", true)]
    public async Task Only_a_confirmation_removes_the_PIN(Confirmation answer, string balloon, bool stays)
    {
        var tray = new Tray(answer);
        await tray.Menu.RemovePinAsync();
        Assert.Equal([balloon], tray.Told);
        Assert.Equal(["Remove the wayPoint PIN"], tray.Ask.Messages);
        Assert.Equal(stays, tray.Lock.PinSet);
    }

    [Fact]
    public async Task An_exception_from_Windows_counts_as_unavailable()
    {
        var tray = new Tray(() => throw new InvalidOperationException("boom"));
        await tray.Menu.RemovePinAsync();
        Assert.Equal(["Windows can't ask right now. The PIN was not removed."], tray.Told);
        Assert.True(tray.Lock.PinSet);
    }

    [Fact]
    public async Task A_file_that_cannot_be_removed_says_so_and_changes_nothing()
    {
        var tray = new Tray(Confirmation.Confirmed);
        tray.Store.FailDelete = true;
        await tray.Menu.RemovePinAsync();
        Assert.Equal(["wayPoint can't remove the PIN file. Nothing was changed."], tray.Told);
        Assert.True(tray.Lock.PinSet);
    }

    [Fact]
    public async Task A_second_press_during_a_prompt_does_nothing()
    {
        var held = new TaskCompletionSource<Confirmation>();
        var tray = new Tray(() => held.Task);
        var first = tray.Menu.RemovePinAsync();
        await tray.Menu.RemovePinAsync();
        Assert.Single(tray.Ask.Messages);
        held.SetResult(Confirmation.Confirmed);
        await first;
        Assert.Equal(["The PIN is removed."], tray.Told);
        // Once it is over, a prompt can be made again.
        Assert.False(tray.Lock.PinSet);
    }

    private static string Root()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "WayPoint.slnx"))) root = root.Parent;
        return root!.FullName;
    }

    [Fact]
    public void No_other_test_file_names_the_DPAPI_or_Windows_classes()
    {
        string[] banned = ["Dpapi" + "Protector", "Windows" + "Confirmation"];
        var offenders = Directory.EnumerateFiles(Path.Combine(Root(), "tests"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Where(f => Path.GetFileName(f) != "TrayMenuTests.cs")
            .Where(f => banned.Any(File.ReadAllText(f).Contains))
            .ToList();
        Assert.Empty(offenders);
    }
}
