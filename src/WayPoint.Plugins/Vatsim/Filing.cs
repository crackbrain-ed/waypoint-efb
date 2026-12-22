using System.Collections.Immutable;
using System.Text.Json;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.Vatsim;

/// <summary>
/// Files on myVATSIM's own form. Its script (filing.js) reads the labelled fields, counts error marks and the one button, and
/// clicks nothing but that button, after reading everything again in the same call.
/// </summary>
public sealed partial class VatsimPlugin : IFilingPage, IFilesPlans
{
    Answer<FilingLook> IFilingPage.Read(string json) =>
        PageJson.Read(json, Form) is { } look ? Answer.Of(look) : Answer.CantTell<FilingLook>("the page's answer has another shape");

    /// <summary>Names that were never asked for are dropped.</summary>
    private static FilingLook? Form(JsonElement root)
    {
        if (root.Bool("ready") is not { } ready || root.Bool("signIn") is not { } signIn || root.Bool("robot") is not { } robot
            || !root.TryGetProperty("origin", out var o) || o.ValueKind != JsonValueKind.Number || !o.TryGetDouble(out var origin)
            || root.Whole("errors") is not (>= 0 and var errors) || root.Whole("buttons") is not (>= 0 and var buttons) || root.Whole("usable") is not (>= 0 and var usable)
            || !root.TryGetProperty("fields", out var f) || f.ValueKind != JsonValueKind.Object) return null;
        var fields = ImmutableDictionary.CreateBuilder<string, string?>();
        foreach (var (name, _) in FilingFields.All)
        {
            if (!f.TryGetProperty(name, out var v)) { fields[name] = null; continue; }
            if (v.ValueKind is not (JsonValueKind.String or JsonValueKind.Null)) return null;
            fields[name] = v.GetString() is { Length: <= FilingFields.Longest } value ? value : null;
        }
        return new(ready, signIn, robot, origin, errors, buttons, usable, fields.ToImmutable());
    }

    public async Task<Answer<ActState>> FileAsync(FilingHandOver plan, IFilingForm form, CancellationToken ct)
    {
        var said = await form.PressAsync(JsonSerializer.Serialize(new { @do = "press", origin = form.Origin, values = Values(plan) }), ct);
        return said.Is(out var json) && PageJson.Read(json, r => r.Bool("pressed") == true ? "pressed" : null) is not null
            ? Answer.Of(ActState.Done) : Answer.CantTell<ActState>("the page did not say that it was pressed");
    }

    /// <summary>What the form has to hold at the press. A field it does not have is not asked for.</summary>
    private static Dictionary<string, string> Values(FilingHandOver plan) => new (string Field, string? Value)[]
    {
        ("callsign", plan.Callsign), ("type", plan.AircraftType), ("departure", plan.From), ("destination", plan.To), ("alternate", plan.Alternate),
        ("level", plan.Level), ("offBlock", plan.OffBlock), ("route", plan.Route), ("equipment", plan.Equipment), ("transponder", plan.Transponder),
        ("speed", plan.Speed), ("eet", plan.Enroute), ("endurance", plan.Endurance), ("pob", plan.PersonsOnBoard), ("remarks", plan.Remarks),
    }.Where(v => v.Value is not null).ToDictionary(v => v.Field, v => v.Value!);
}
