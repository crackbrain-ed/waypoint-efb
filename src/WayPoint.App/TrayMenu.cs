using WayPoint.Core.Lock;

namespace WayPoint.App;

/// <summary>The tray's menu without Windows Forms, so it can be tested.</summary>
public sealed class TrayMenu(PinLock pin, IUserConfirmation confirmation, Action<string> tell, Action open, Action exit)
{
    public const string Prompt = "Remove the wayPoint PIN";
    private int _asking;

    /// <summary>Open, Lock and Remove PIN (the last two only while a PIN is set), Exit.</summary>
    public IReadOnlyList<(string Text, Action Go)> Items()
    {
        var items = new List<(string, Action)> { ("Open", open) };
        if (pin.PinSet)
        {
            items.Add(("Lock", () => pin.LockAll()));
            items.Add(("Remove PIN", () => _ = RemovePinAsync()));
        }
        items.Add(("Exit", exit));
        return items;
    }

    /// <summary>One prompt at a time: a second press while Windows is asking does nothing.</summary>
    public async Task RemovePinAsync()
    {
        if (Interlocked.Exchange(ref _asking, 1) == 1) return;
        try
        {
            Confirmation answer;
            try { answer = await confirmation.AskAsync(Prompt); }
            catch (Exception) { answer = Confirmation.Unavailable; }
            switch (answer)
            {
                case Confirmation.Confirmed:
                    tell(pin.RemoveConfirmed() ? "The PIN is removed." : "wayPoint can't remove the PIN file. Nothing was changed.");
                    break;
                case Confirmation.NotSetUp:
                    tell("Windows Hello isn't set up, so the PIN was not removed. Set it up in Windows Settings and try again.");
                    break;
                case Confirmation.Refused:
                    tell("Windows didn't confirm it is you. The PIN was not removed.");
                    break;
                default:
                    tell("Windows can't ask right now. The PIN was not removed.");
                    break;
            }
        }
        finally { Interlocked.Exchange(ref _asking, 0); }
    }
}
