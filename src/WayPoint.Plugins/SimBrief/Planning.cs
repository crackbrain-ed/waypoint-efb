using System.Collections.Immutable;
using System.Text.Json;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.SimBrief;

/// <summary>
/// Makes a plan on SimBrief's own planning page, which takes the flight in its address. Its script (planning.js) reads the named
/// fields and counts the one button, and clicks nothing but that button, after comparing every value again in the same call.
/// </summary>
public sealed partial class SimBriefPlugin : IPlanningPage, IMakesPlans
{
    private static readonly PluginPlanning PlanningPage = new("dispatch.simbrief.com", "/options/custom",
    [
        new("orig", PlanningValue.From), new("dest", PlanningValue.To), new("type", PlanningValue.AircraftType), new("reg", PlanningValue.Registration),
        new("airline", PlanningValue.AirlineCode), new("fltnum", PlanningValue.FlightNumber), new("callsign", PlanningValue.Callsign),
        new("deph", PlanningValue.DepartsHour), new("depm", PlanningValue.DepartsMinute), new("static_id", PlanningValue.Tag),
    ]) { Script = "planning", Button = "Generate Flight", MadePath = "/briefing" };

    Answer<PlanningLook> IPlanningPage.Read(string json) =>
        PageJson.Read(json, Form) is { } look ? Answer.Of(look) : Answer.CantTell<PlanningLook>("the page's answer has another shape");

    /// <summary>What the sign-in's look has, the document and the fields. Names of no field are dropped.</summary>
    private static PlanningLook? Form(JsonElement root)
    {
        if (Read(root) is not { } look || !root.TryGetProperty("origin", out var o) || o.ValueKind != JsonValueKind.Number || !o.TryGetDouble(out var origin)
            || !root.TryGetProperty("fields", out var f) || f.ValueKind != JsonValueKind.Object) return null;
        var fields = ImmutableDictionary.CreateBuilder<string, string?>();
        foreach (var (name, _) in PlanningPage.Fields)
        {
            if (!f.TryGetProperty(name, out var v)) continue;
            if (v.ValueKind is not (JsonValueKind.String or JsonValueKind.Null)) return null;
            fields[name] = v.GetString();
        }
        return new(look.Ready, look.SignIn, look.Robot, origin, look.Buttons, fields.ToImmutable()) { Airframes = look.Airframes };
    }

    public async Task<Answer<ActState>> MakeAsync(PlanningHandOver flight, IOpenForm form, CancellationToken ct)
    {
        var said = await form.PressAsync(ct);
        return said.Is(out var json) && PageJson.Read(json, r => r.Bool("pressed") == true ? "pressed" : null) is not null
            ? Answer.Of(ActState.Done) : Answer.CantTell<ActState>("the page did not say that it was pressed");
    }
}
