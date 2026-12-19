using WayPoint.Core.Lock;

namespace WayPoint.App;

/// <summary>Reads Windows Firewall's rules to guess whether phones get in. It only reads; no rule is ever changed.</summary>
public sealed class WindowsFirewallCheck : IFirewallCheck
{
    public FirewallGuess Check(int port, string exePath)
    {
        try
        {
            var type = Type.GetTypeFromProgID("HNetCfg.FwPolicy2");
            if (type is null) return FirewallGuess.CantTell;
            dynamic policy = Activator.CreateInstance(type)!;
            int profiles = policy.CurrentProfileTypes;
            // The profile that is current; the first set bit stands for the mask's single network in the usual case.
            int one = profiles == 0 ? 0 : profiles & -profiles;
            bool enabled = policy.FirewallEnabled[one == 0 ? 2 : one];
            if (!enabled) return FirewallGuess.Open;
            var rules = new List<FwRule>();
            foreach (dynamic rule in policy.Rules)
            {
                // Direction 1 is in; action 0 is block, 1 is allow.
                string protocol = rule.Protocol == 6 ? "TCP" : rule.Protocol == 256 ? "*" : "other";
                rules.Add(new FwRule((bool)rule.Enabled, (int)rule.Direction == 1, (int)rule.Action == 1, protocol,
                    (string?)rule.LocalPorts ?? "*", (string?)rule.ApplicationName, (int)rule.Profiles));
            }
            return FirewallRules.Judge(enabled, profiles, rules, port, exePath);
        }
        catch (Exception)
        {
            return FirewallGuess.CantTell;
        }
    }
}
