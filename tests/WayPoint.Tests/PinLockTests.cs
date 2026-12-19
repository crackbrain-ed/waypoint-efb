using WayPoint.Core.Lock;

namespace WayPoint.Tests;

public class PinLockTests
{
    private static readonly string Pin = Pins.NewPin();
    private static readonly string Other = Other_();
    private static string Other_() { string p; do p = Pins.NewPin(); while (p == Pin); return p; }

    private sealed class Lockbox
    {
        public InMemoryPinStore Store { get; } = new();
        public ManualClock Clock { get; } = new();
        public int Asks, Messages;
        public PinLock Lock { get; private set; }
        public InMemoryDeviceStore Devices { get; } = new();
        // A null PIN means no PIN is set; the default is the test's own.
        public Lockbox(string? pin = "", int minutes = 15)
        {
            if (pin == "") pin = Pin;
            if (pin is not null) { Store.Record = Pins.Cheap(pin, minutes); Store.State = PinFile.Held; }
            Lock = new PinLock(Store, Clock, () => Asks, Devices, () => Messages);
        }
        /// <summary>A new program run on the same files.</summary>
        public void Restart() => Lock = new PinLock(Store, Clock, () => Asks, Devices);
        public async Task<string> Device(string from = "10.0.0.5") => (await Lock.UnlockDeviceAsync(Pin, from)).Token!;
        public async Task<string> Unlocked() => (await Lock.UnlockAsync(Pin)).Token!;
    }

    [Fact]
    public async Task Any_unlocked_is_false_only_while_a_PIN_is_set_and_no_screen_is_open()
    {
        Assert.True(new Lockbox(pin: null).Lock.AnyUnlocked);
        var box = new Lockbox();
        Assert.False(box.Lock.AnyUnlocked);
        var one = await box.Unlocked();
        var two = await box.Unlocked();
        box.Lock.Lock(one);
        Assert.True(box.Lock.AnyUnlocked);
        box.Lock.Lock(two);
        Assert.False(box.Lock.AnyUnlocked);

        await box.Unlocked();
        box.Lock.LockAll();
        Assert.False(box.Lock.AnyUnlocked);

        // Asking renews nothing: the token still runs out.
        await box.Unlocked();
        box.Clock.Advance(TimeSpan.FromMinutes(10));
        Assert.True(box.Lock.AnyUnlocked);
        box.Clock.Advance(TimeSpan.FromMinutes(6));
        Assert.False(box.Lock.AnyUnlocked);

        var never = new Lockbox(minutes: 0);
        await never.Unlocked();
        never.Clock.Advance(TimeSpan.FromDays(2));
        Assert.True(never.Lock.AnyUnlocked);

        var unreadable = new InMemoryPinStore { State = PinFile.Unreadable };
        Assert.False(new PinLock(unreadable, box.Clock, () => 0).AnyUnlocked);
    }

    [Theory]
    [InlineData("1234", true)]
    [InlineData("12345678", true)]
    [InlineData("123", false)]
    [InlineData("123456789", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("12a4", false)]
    [InlineData("12 4", false)]
    [InlineData(" 1234", false)]
    [InlineData("١٢٣٤", false)]
    public void A_PIN_is_four_to_eight_ascii_digits(string? typed, bool ok) => Assert.Equal(ok, PinHash.IsPin(typed));

    [Fact]
    public async Task Without_a_PIN_nothing_is_locked_and_unlock_gives_no_token()
    {
        var box = new Lockbox(null);
        Assert.True(box.Lock.Allows(null));
        Assert.False(box.Lock.PinSet);
        Assert.False(box.Lock.Status(null).Locked);
        Assert.Equal(new PinAnswer(PinResult.Ok), await box.Lock.UnlockAsync(null));
        Assert.False(box.Lock.LockAll());
        Assert.Equal(PinResult.NoPin, (await box.Lock.RemoveAsync(null)).Result);
    }

    [Fact]
    public async Task A_PIN_set_starts_locked_and_the_right_PIN_gives_a_token()
    {
        var box = new Lockbox();
        Assert.False(box.Lock.Allows(null));
        Assert.True(box.Lock.Status(null).Locked);
        var token = await box.Unlocked();
        Assert.True(box.Lock.Allows(token));
        Assert.False(box.Lock.Status(token).Locked);
        Assert.False(box.Lock.Allows("made-up"));
    }

    [Fact]
    public async Task Asks_are_counted_only_for_a_locked_caller()
    {
        var box = new Lockbox { Asks = 2, Messages = 3 };
        Assert.Equal((2, 3), (box.Lock.Status(null).AsksWaiting, box.Lock.Status(null).MessagesWaiting));
        var open = box.Lock.Status(await box.Unlocked());
        Assert.Equal((0, 0), (open.AsksWaiting, open.MessagesWaiting));
        Assert.Equal(0, box.Lock.DeviceStatus(null, "10.0.0.5").MessagesWaiting);
    }

    [Fact]
    public async Task A_token_expires_exactly_at_the_setting_and_input_keeps_it_open()
    {
        var box = new Lockbox(minutes: 5);
        var token = await box.Unlocked();
        box.Clock.Advance(TimeSpan.FromMinutes(5) - TimeSpan.FromTicks(1));
        Assert.True(box.Lock.Input(token));
        box.Clock.Advance(TimeSpan.FromMinutes(5) - TimeSpan.FromTicks(1));
        Assert.True(box.Lock.Allows(token));
        box.Clock.Advance(TimeSpan.FromTicks(1));
        Assert.False(box.Lock.Allows(token));
        Assert.False(box.Lock.Input(token));
    }

    [Fact]
    public async Task Reads_do_not_renew_a_token()
    {
        var box = new Lockbox(minutes: 5);
        var token = await box.Unlocked();
        for (var i = 0; i < 4; i++)
        {
            box.Clock.Advance(TimeSpan.FromMinutes(1.3));
            Assert.True(box.Lock.Allows(token) || i == 3);
            box.Lock.Status(token);
        }
        Assert.False(box.Lock.Allows(token));
    }

    [Fact]
    public async Task Never_does_not_expire_and_a_shorter_setting_applies_to_open_tokens()
    {
        var box = new Lockbox(minutes: 0);
        var token = await box.Unlocked();
        box.Clock.Advance(TimeSpan.FromDays(3));
        Assert.True(box.Lock.Allows(token));
        Assert.Equal(PinResult.Ok, box.Lock.SetLockAfter(1, token));
        Assert.False(box.Lock.Allows(token));
    }

    [Fact]
    public async Task A_wall_clock_set_back_does_not_lengthen_the_lock()
    {
        var box = new Lockbox(minutes: 1);
        var token = await box.Unlocked();
        box.Clock.SetWall(Support.T0.AddDays(-30));
        box.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.False(box.Lock.Allows(token));
    }

    [Fact]
    public async Task The_first_PIN_defaults_to_fifteen_minutes_and_a_change_keeps_the_setting()
    {
        var box = new Lockbox(null);
        var first = await box.Lock.SetAsync(Pin, null, null);
        Assert.Equal(PinResult.Ok, first.Result);
        Assert.Equal(15, box.Lock.LockAfterMinutes);
        Assert.Equal(PinResult.Ok, box.Lock.SetLockAfter(60, first.Token));
        Assert.Equal(PinResult.Ok, (await box.Lock.SetAsync(Other, Pin, null)).Result);
        Assert.Equal(60, box.Lock.LockAfterMinutes);
        Assert.Equal(60, box.Store.Record!.LockAfterMinutes);
    }

    [Theory]
    [InlineData(0, PinResult.Ok)]
    [InlineData(1, PinResult.Ok)]
    [InlineData(5, PinResult.Ok)]
    [InlineData(15, PinResult.Ok)]
    [InlineData(30, PinResult.Ok)]
    [InlineData(60, PinResult.Ok)]
    [InlineData(2, PinResult.BadMinutes)]
    [InlineData(-1, PinResult.BadMinutes)]
    [InlineData(61, PinResult.BadMinutes)]
    public async Task Lock_after_takes_only_the_listed_values(int minutes, PinResult expected)
    {
        var box = new Lockbox();
        Assert.Equal(expected, box.Lock.SetLockAfter(minutes, await box.Unlocked()));
        if (expected == PinResult.Ok) Assert.Equal(minutes, box.Store.Record!.LockAfterMinutes);
    }

    [Fact]
    public void Lock_after_needs_a_PIN()
    {
        Assert.Equal(PinResult.NoPin, new Lockbox(null).Lock.SetLockAfter(5, null));
    }

    [Fact]
    public async Task Five_wrong_tries_then_the_wait_doubles_to_a_cap()
    {
        var box = new Lockbox();
        for (var i = 0; i < 4; i++) Assert.Equal(new PinAnswer(PinResult.WrongPin), await box.Lock.UnlockAsync("00000000"));
        var seconds = new List<int>();
        for (var i = 0; i < 12; i++)
        {
            var answer = await box.Lock.UnlockAsync("00000000");
            Assert.Equal(PinResult.WrongPin, answer.Result);
            seconds.Add(answer.WaitSeconds);
            box.Clock.Advance(TimeSpan.FromSeconds(answer.WaitSeconds));
        }
        Assert.Equal([30, 60, 120, 240, 480, 960, 1920, 3600, 3600, 3600, 3600, 3600], seconds);
    }

    [Fact]
    public async Task A_try_during_the_wait_is_refused_even_with_the_right_PIN_and_does_not_lengthen_it()
    {
        var box = new Lockbox();
        for (var i = 0; i < 5; i++) await box.Lock.UnlockAsync("00000000");
        box.Clock.Advance(TimeSpan.FromSeconds(10));
        var during = await box.Lock.UnlockAsync(Pin);
        Assert.Equal(new PinAnswer(PinResult.Waiting, WaitSeconds: 20), during);
        Assert.Equal(20, box.Lock.Status(null).WaitSeconds);
        box.Clock.Advance(TimeSpan.FromSeconds(20));
        Assert.NotNull((await box.Lock.UnlockAsync(Pin)).Token);
        // A right PIN resets the count: the next wrong try is the first again.
        Assert.Equal(new PinAnswer(PinResult.WrongPin), await box.Lock.UnlockAsync("00000000"));
    }

    [Fact]
    public async Task Waits_round_up()
    {
        var box = new Lockbox();
        for (var i = 0; i < 5; i++) await box.Lock.UnlockAsync("00000000");
        box.Clock.Advance(TimeSpan.FromSeconds(29.5));
        Assert.Equal(1, box.Lock.Status(null).WaitSeconds);
    }

    [Fact]
    public async Task A_very_high_count_does_not_overflow()
    {
        var box = new Lockbox();
        PinAnswer last = new(PinResult.Ok);
        for (var i = 0; i < 80; i++)
        {
            last = await box.Lock.UnlockAsync("00000000");
            box.Clock.Advance(TimeSpan.FromSeconds(last.WaitSeconds));
        }
        Assert.Equal(new PinAnswer(PinResult.WrongPin, WaitSeconds: 3600), last);
    }

    [Fact]
    public async Task Parallel_wrong_tries_cannot_slip_past_the_fifth()
    {
        var box = new Lockbox();
        var answers = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => box.Lock.UnlockAsync("00000000")));
        Assert.Equal(5, answers.Count(a => a.Result == PinResult.WrongPin));
        Assert.Equal(15, answers.Count(a => a.Result == PinResult.Waiting));
    }

    [Fact]
    public async Task Wrong_current_PINs_in_settings_count_like_wrong_unlocks()
    {
        var box = new Lockbox();
        for (var i = 0; i < 5; i++) Assert.Equal(PinResult.WrongPin, (await box.Lock.SetAsync(Other, "00000000", null)).Result);
        Assert.Equal(PinResult.Waiting, (await box.Lock.UnlockAsync(Pin)).Result);
        Assert.Equal(PinResult.Waiting, (await box.Lock.RemoveAsync(Pin)).Result);
        Assert.True(box.Store.State == PinFile.Held);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("12")]
    [InlineData("abcd")]
    public async Task Text_that_is_not_a_PIN_is_refused_without_counting(string? typed)
    {
        var box = new Lockbox();
        for (var i = 0; i < 10; i++) Assert.Equal(PinResult.BadPin, (await box.Lock.UnlockAsync(typed)).Result);
        Assert.Equal(PinResult.BadPin, (await box.Lock.SetAsync(Other, typed, null)).Result);
        Assert.Equal(PinResult.BadPin, (await box.Lock.RemoveAsync(typed)).Result);
        Assert.Equal(0, box.Lock.Status(null).WaitSeconds);
        Assert.NotNull((await box.Lock.UnlockAsync(Pin)).Token);
    }

    [Fact]
    public async Task A_change_needs_the_current_PIN_and_a_new_one_that_is_valid()
    {
        var box = new Lockbox();
        Assert.Equal(PinResult.BadPin, (await box.Lock.SetAsync("123", Pin, null)).Result);
        Assert.Equal(PinResult.BadPin, (await box.Lock.SetAsync(Other, null, null)).Result);
        Assert.Equal(PinResult.WrongPin, (await box.Lock.SetAsync(Other, "00000000", null)).Result);
        Assert.True(PinHashMatches(box, Pin));
    }

    private static bool PinHashMatches(Lockbox box, string pin) => box.Store.Record!.Pin.Matches(pin);

    [Fact]
    public async Task After_a_change_the_caller_stays_open_and_others_lock()
    {
        var box = new Lockbox();
        var mine = await box.Unlocked();
        var other = await box.Unlocked();
        var answer = await box.Lock.SetAsync(Other, Pin, mine);
        Assert.Equal(PinResult.Ok, answer.Result);
        Assert.Equal(mine, answer.Token);
        Assert.True(box.Lock.Allows(mine));
        Assert.False(box.Lock.Allows(other));
        Assert.Equal(PinResult.WrongPin, (await box.Lock.UnlockAsync(Pin)).Result);
        Assert.NotNull((await box.Lock.UnlockAsync(Other)).Token);
    }

    [Fact]
    public async Task A_change_never_brings_back_a_token_that_was_dropped()
    {
        var box = new Lockbox(minutes: 1);
        var mine = await box.Unlocked();
        box.Clock.Advance(TimeSpan.FromMinutes(2));
        var answer = await box.Lock.SetAsync(Other, Pin, mine);
        Assert.Equal(PinResult.Ok, answer.Result);
        Assert.Null(answer.Token);
        Assert.False(box.Lock.Allows(mine));
    }

    [Fact]
    public async Task The_first_PIN_unlocks_the_screen_that_set_it()
    {
        var box = new Lockbox(null);
        var answer = await box.Lock.SetAsync(Pin, null, null);
        Assert.True(box.Lock.Allows(answer.Token));
        Assert.False(box.Lock.Allows(null));
        Assert.True(box.Lock.PinSet);
    }

    [Fact]
    public async Task A_store_that_cannot_save_changes_nothing_not_even_tokens()
    {
        var box = new Lockbox();
        var mine = await box.Unlocked();
        box.Store.FailSave = true;
        Assert.Equal(PinResult.Unavailable, (await box.Lock.SetAsync(Other, Pin, mine)).Result);
        Assert.Equal(PinResult.Unavailable, box.Lock.SetLockAfter(5, mine));
        Assert.True(box.Lock.Allows(mine));
        Assert.Equal(15, box.Lock.LockAfterMinutes);
        Assert.True(PinHashMatches(box, Pin));
        Assert.Equal(PinResult.Ok, (await box.Lock.UnlockAsync(Pin)).Result);
    }

    [Fact]
    public async Task A_store_that_cannot_delete_keeps_the_PIN()
    {
        var box = new Lockbox();
        var mine = await box.Unlocked();
        box.Store.FailDelete = true;
        Assert.Equal(PinResult.Unavailable, (await box.Lock.RemoveAsync(Pin)).Result);
        Assert.True(box.Lock.PinSet);
        Assert.True(box.Lock.Allows(mine));
        Assert.False(box.Lock.RemoveConfirmed());
        Assert.True(box.Lock.PinSet);
    }

    [Fact]
    public async Task Remove_needs_the_current_PIN_and_resets_the_wait()
    {
        var box = new Lockbox();
        for (var i = 0; i < 5; i++) await box.Lock.UnlockAsync("00000000");
        box.Clock.Advance(TimeSpan.FromSeconds(30));
        Assert.Equal(PinResult.WrongPin, (await box.Lock.RemoveAsync("00000000")).Result);
        box.Clock.Advance(TimeSpan.FromSeconds(60));
        Assert.Equal(PinResult.Ok, (await box.Lock.RemoveAsync(Pin)).Result);
        Assert.False(box.Lock.PinSet);
        Assert.True(box.Lock.Allows(null));
        Assert.Equal(PinFile.None, box.Store.State);
        Assert.Equal(0, box.Lock.Status(null).WaitSeconds);
    }

    [Fact]
    public async Task Lock_drops_one_token_and_LockAll_drops_all()
    {
        var box = new Lockbox();
        var a = await box.Unlocked();
        var b = await box.Unlocked();
        box.Lock.Lock(a);
        Assert.False(box.Lock.Allows(a));
        Assert.True(box.Lock.Allows(b));
        Assert.True(box.Lock.LockAll());
        Assert.False(box.Lock.Allows(b));
    }

    [Fact]
    public async Task A_file_that_cannot_be_read_locks_and_is_read_again_by_the_next_status()
    {
        var store = new InMemoryPinStore { State = PinFile.Unreadable };
        var clock = new ManualClock();
        var pinLock = new PinLock(store, clock, () => 0);
        Assert.True(pinLock.PinSet);
        Assert.False(pinLock.Allows(null));
        Assert.Equal(PinResult.Unavailable, (await pinLock.UnlockAsync(Pin)).Result);
        Assert.Equal(PinResult.Unavailable, (await pinLock.SetAsync(Pin, null, null)).Result);
        Assert.Equal(PinResult.Unavailable, (await pinLock.RemoveAsync(Pin)).Result);
        Assert.True(pinLock.Status(null).Locked);
        store.State = PinFile.Held;
        store.Record = Pins.Cheap(Pin);
        Assert.NotNull((await pinLock.UnlockAsync(Pin)).Token);
    }

    [Fact]
    public void RemoveConfirmed_clears_a_file_that_cannot_be_read()
    {
        var store = new InMemoryPinStore { State = PinFile.Unreadable };
        var pinLock = new PinLock(store, new ManualClock(), () => 0);
        Assert.True(pinLock.RemoveConfirmed());
        Assert.False(pinLock.PinSet);
        Assert.True(pinLock.Allows(null));
    }

    [Fact]
    public async Task Lock_after_needs_a_live_token()
    {
        var box = new Lockbox();
        Assert.Equal(PinResult.Unavailable, box.Lock.SetLockAfter(5, null));
        Assert.Equal(PinResult.Unavailable, box.Lock.SetLockAfter(5, "made-up"));
        Assert.Equal(15, box.Store.Record!.LockAfterMinutes);
        await box.Unlocked();
    }

    [Fact]
    public async Task A_change_does_not_save_over_a_PIN_removed_while_it_hashed()
    {
        // The removal lands at a different point of the change each round; none may leave a PIN behind, and a round
        // that lands between the check and the save is refused as no PIN.
        var refused = 0;
        for (var delay = 0; delay < 40; delay += 2)
        {
            var box = new Lockbox();
            var mine = await box.Unlocked();
            var change = box.Lock.SetAsync(Other, Pin, mine);
            await Task.Delay(delay);
            Assert.True(box.Lock.RemoveConfirmed());
            var answer = await change;
            if (answer.Result == PinResult.NoPin) refused++;
            else Assert.Equal(PinResult.Ok, answer.Result);
            // Ok here means the change was saved first and the removal came after it.
            Assert.False(box.Lock.PinSet);
            Assert.Null(box.Store.Record);
        }
        Assert.True(refused > 0);
    }

    [Fact]
    public async Task A_PIN_removed_while_hashing_answers_as_no_PIN()
    {
        var box = new Lockbox();
        var task = box.Lock.UnlockAsync(Pin);
        box.Lock.RemoveConfirmed();
        var answer = await task;
        Assert.True(answer.Result is PinResult.NoPin or PinResult.Ok);
        Assert.False(box.Lock.PinSet);
    }

    [Fact]
    public void A_restart_on_the_same_store_starts_locked()
    {
        var box = new Lockbox();
        var again = new PinLock(box.Store, new ManualClock(), () => 0);
        Assert.True(again.Status(null).Locked);
    }

    [Fact]
    public void A_hash_prints_no_bytes()
    {
        var hash = PinHash.Create("12345678");
        Assert.Equal("PinHash", hash.ToString());
    }

    [Fact]
    public async Task A_device_unlock_returns_a_token_the_device_side_allows()
    {
        var box = new Lockbox();
        var token = await box.Device();
        Assert.True(box.Lock.AllowsDevice(token));
        Assert.False(box.Lock.AllowsDevice("nope"));
        Assert.False(box.Lock.AllowsDevice(null));
        Assert.Equal(1, box.Lock.Devices);
        Assert.False(box.Lock.DeviceStatus(token, "10.0.0.5").Locked);
        Assert.True(box.Lock.DeviceStatus(null, "10.0.0.5").Locked);
        box.Asks = 3;
        Assert.Equal(0, box.Lock.DeviceStatus(null, "10.0.0.5").AsksWaiting);
        Assert.Equal(3, box.Lock.DeviceStatus(token, "10.0.0.5").AsksWaiting);
        Assert.Equal(PinResult.BadPin, (await box.Lock.UnlockDeviceAsync("12", "10.0.0.5")).Result);
    }

    [Fact]
    public async Task A_device_token_is_not_a_PC_token_and_the_reverse()
    {
        var box = new Lockbox();
        var device = await box.Device();
        var pc = await box.Unlocked();
        Assert.False(box.Lock.Allows(device));
        Assert.False(box.Lock.AllowsDevice(pc));
        Assert.True(box.Lock.Allows(pc));
    }

    [Fact]
    public async Task A_device_is_never_allowed_without_a_readable_PIN()
    {
        var none = new Lockbox(pin: null);
        Assert.False(none.Lock.AllowsDevice("any"));
        Assert.Equal(PinResult.NoPin, (await none.Lock.UnlockDeviceAsync(Pin, "10.0.0.5")).Result);
        Assert.False(none.Lock.PinHeld);

        var box = new Lockbox();
        var token = await box.Device();
        box.Store.State = PinFile.Unreadable;
        box.Store.Record = null;
        var again = new PinLock(box.Store, box.Clock, () => 0, box.Devices);
        Assert.True(again.PinSet);
        Assert.False(again.PinHeld);
        Assert.False(again.AllowsDevice(token));
        Assert.Equal(PinResult.Unavailable, (await again.UnlockDeviceAsync(Pin, "10.0.0.5")).Result);
    }

    [Fact]
    public async Task A_device_session_survives_a_new_lock_on_the_same_store()
    {
        var box = new Lockbox();
        var token = await box.Device();
        Assert.DoesNotContain(token, box.Devices.Kept.Select(d => d.Hash));
        box.Restart();
        Assert.True(box.Lock.AllowsDevice(token));
    }

    [Fact]
    public async Task A_device_session_ends_after_30_days()
    {
        var box = new Lockbox(minutes: 0);
        var token = await box.Device();
        box.Clock.Advance(TimeSpan.FromDays(29));
        Assert.True(box.Lock.AllowsDevice(token));
        box.Clock.Advance(TimeSpan.FromDays(1.1));
        Assert.False(box.Lock.AllowsDevice(token));
        Assert.Equal(0, box.Lock.Devices);
    }

    [Fact]
    public async Task Changing_the_PIN_or_locking_all_ends_device_sessions()
    {
        var box = new Lockbox();
        var token = await box.Device();
        box.Lock.LockAll();
        Assert.False(box.Lock.AllowsDevice(token));

        token = await box.Device();
        var pc = await box.Unlocked();
        Assert.Equal(PinResult.Ok, (await box.Lock.SetAsync(Other, Pin, pc)).Result);
        Assert.False(box.Lock.AllowsDevice(token));
        Assert.Empty(box.Devices.Kept);

        var second = new Lockbox();
        token = await second.Device();
        Assert.Equal(PinResult.Ok, (await second.Lock.RemoveAsync(Pin)).Result);
        Assert.False(second.Lock.AllowsDevice(token));

        var third = new Lockbox();
        token = await third.Device();
        Assert.True(third.Lock.RemoveConfirmed());
        Assert.Equal(0, third.Lock.Devices);
        Assert.Empty(third.Devices.Kept);
    }

    [Fact]
    public async Task Wrong_device_PINs_never_delay_the_PC()
    {
        var box = new Lockbox();
        PinAnswer last = new(PinResult.Ok);
        for (var i = 0; i < 5; i++) last = await box.Lock.UnlockDeviceAsync(Other, "10.0.0.5");
        Assert.Equal(PinResult.WrongPin, last.Result);
        Assert.Equal(60, last.WaitSeconds);
        Assert.Equal(PinResult.Waiting, (await box.Lock.UnlockDeviceAsync(Pin, "10.0.0.5")).Result);
        Assert.Equal(60, box.Lock.DeviceStatus(null, "10.0.0.5").WaitSeconds);
        Assert.Equal(0, box.Lock.Status(null).WaitSeconds);
        Assert.Equal(PinResult.Ok, (await box.Lock.UnlockAsync(Pin)).Result);
        Assert.Equal(PinResult.Ok, (await box.Lock.UnlockDeviceAsync(Pin, "10.0.0.6")).Result);
    }

    [Fact]
    public async Task Removing_the_PIN_raises_PinRemoved()
    {
        var box = new Lockbox();
        var raised = 0;
        box.Lock.PinRemoved += () => raised++;
        Assert.Equal(PinResult.WrongPin, (await box.Lock.RemoveAsync(Other)).Result);
        Assert.Equal(0, raised);
        Assert.Equal(PinResult.Ok, (await box.Lock.RemoveAsync(Pin)).Result);
        Assert.Equal(1, raised);

        var tray = new Lockbox();
        tray.Lock.PinRemoved += () => raised++;
        tray.Lock.RemoveConfirmed();
        Assert.Equal(2, raised);
    }

    [Fact]
    public async Task At_most_twenty_device_sessions_are_kept()
    {
        var box = new Lockbox();
        var first = await box.Device();
        for (var i = 0; i < 20; i++) await box.Device();
        Assert.Equal(20, box.Lock.Devices);
        Assert.False(box.Lock.AllowsDevice(first));
    }

    [Fact]
    public async Task A_device_session_that_cannot_be_saved_still_opens_this_run()
    {
        var box = new Lockbox();
        box.Devices.FailSave = true;
        var token = await box.Device();
        Assert.True(box.Lock.AllowsDevice(token));
        box.Restart();
        Assert.False(box.Lock.AllowsDevice(token));
    }
}
