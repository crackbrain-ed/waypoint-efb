namespace WayPoint.Core.Lock;

public enum FirewallGuess { Open, LikelyBlocked, CantTell }

/// <param name="Protocol">"TCP", "UDP", or "*" for any.</param>
/// <param name="LocalPorts">"*", or a list like "80,9000-9100".</param>
/// <param name="Profiles">The Windows profile mask: 1 domain, 2 private, 4 public.</param>
public sealed record FwRule(bool Enabled, bool Inbound, bool Allow, string Protocol, string LocalPorts, string? Program, int Profiles);

public interface IFirewallCheck
{
    /// <summary>Reads only. Never changes a rule.</summary>
    FirewallGuess Check(int port, string exePath);
}

/// <summary>A guess from the firewall's rules, never a change to them.</summary>
public static class FirewallRules
{
    /// <param name="enabledOnCurrent">Null when it can't be read.</param>
    public static FirewallGuess Judge(bool? enabledOnCurrent, int currentProfiles, IReadOnlyList<FwRule>? rules, int port, string exePath)
    {
        if (enabledOnCurrent == false) return FirewallGuess.Open;
        if (rules is null || enabledOnCurrent is null) return FirewallGuess.CantTell;
        return rules.Any(r => Lets(r, currentProfiles, port, exePath)) ? FirewallGuess.Open : FirewallGuess.LikelyBlocked;
    }

    private static bool Lets(FwRule r, int profiles, int port, string exePath)
    {
        if (!r.Enabled || !r.Inbound || !r.Allow || (r.Profiles & profiles) == 0) return false;
        if (!(r.Protocol.Equals("TCP", StringComparison.OrdinalIgnoreCase) || r.Protocol == "*")) return false;
        if (r.Program is { Length: > 0 } program)
            return program.Equals(exePath, StringComparison.OrdinalIgnoreCase);
        return Covers(r.LocalPorts, port);
    }

    private static bool Covers(string list, int port)
    {
        foreach (var part in list.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (part == "*") return true;
            var ends = part.Split('-');
            if (ends.Length == 1 && int.TryParse(ends[0], out var one) && one == port) return true;
            if (ends.Length == 2 && int.TryParse(ends[0], out var low) && int.TryParse(ends[1], out var high) && port >= low && port <= high) return true;
        }
        return false;
    }

    /// <summary>The one line to run in an administrator terminal. Text only.</summary>
    public static string FixCommand(int port) =>
        $"netsh advfirewall firewall add rule name=\"wayPoint\" dir=in action=allow protocol=TCP localport={port} profile=private";
}
