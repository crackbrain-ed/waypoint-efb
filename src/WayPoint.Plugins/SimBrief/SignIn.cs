using System.Collections.Immutable;
using System.Text.Json;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.SimBrief;

/// <summary>What the planning page says: signed in is the one Generate Flight button on it. It lists the pilot's own airframes among the types.</summary>
public sealed partial class SimBriefPlugin : ISignInPage
{
    private const int MostAirframes = 100, LongestName = 60, LongestValue = 41;

    private sealed record Look(bool Ready, bool SignIn, bool Robot, int Buttons, ImmutableList<PageOption> Airframes);

    public Answer<SignInLook> Judge(SeenPage page)
    {
        if (PageJson.Read(page.Json, Read) is not { } look) return Answer.CantTell<SignInLook>("the page's answer has another shape");
        bool? signedIn = !look.Ready ? null
            : look.SignIn || look.Robot || new Uri(page.Address).Host == SignInHost ? false
            : page.AtStart() && look.Buttons == 1 ? true : null;
        return Answer.Of(new SignInLook(signedIn) { Airframes = look.Airframes, MoreToCome = look.Airframes.Count == 0 });
    }

    private static Look? Read(JsonElement root)
    {
        if (root.Bool("ready") is not { } ready || root.Bool("signIn") is not { } signIn || root.Bool("robot") is not { } robot || root.Whole("buttons") is not { } buttons) return null;
        List<PageOption> airframes = [];
        if (root.TryGetProperty("airframes", out var list))
        {
            if (list.ValueKind != JsonValueKind.Array) return null;
            foreach (var a in list.EnumerateArray().Take(MostAirframes))
            {
                if (a.ValueKind != JsonValueKind.Object || a.Text("value") is not { } value || a.Text("text") is not { } text) return null;
                // The script's own cut: one longer than an airframe's stays too long to be one.
                airframes.Add(new(value.Length > LongestValue ? value[..LongestValue] : value, Cut(text)));
            }
        }
        return new(ready, signIn, robot, buttons, [.. airframes]);
    }

    private static string Cut(string value)
    {
        var clean = new string(value.Where(c => !char.IsControl(c)).ToArray());
        return clean.Length <= LongestName ? clean : clean[..(LongestName - 1)] + "…";
    }
}
