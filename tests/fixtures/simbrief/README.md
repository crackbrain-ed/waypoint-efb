# Invented SimBrief responses

Every value here is made up: pilot id `0000000`, username `example-pilot`, callsign `XAMPLE1`, airports `XEXA` to `XEXD`,
waypoints `XAAAA` to `XAAAF`. The shape follows the json=v2 paths of `integrations.md` section 16. Times are written
relative to the example flight's start, 2026-01-10T10:00Z.

The fake source serves them in the order of `script.json` (the last one repeats): the first-run proof, the read at Start
(a plan that is not tonight's), then "I've made the plan". The one token `{static_id}` is replaced by the id of the last
planning page wayPoint would have opened, as if the pilot had generated the plan from it.

A read by id does not move the script. Asked for the id of that last planning page, the fake source answers with
`matching.json`; asked for any other, with `unknown-id.json` as a 400. What SimBrief really answers for an id it does not
know is not recorded, so that body is a guess.

`matching-seconds.json` is `matching.json` with its durations as plain seconds; every other file writes them as `H:MM:SS`,
as SimBrief does.

`matching.json`, `matching-seconds.json` and `vamsys.json` carry winds in the navlog, and `vamsys.json` scheduled
times too, so a debrief on the fake flight can judge air time and On time. The other files have neither, for the
left-out case.

## What is read from a plan

A field that is absent or in another form is null, never 0. Durations above 48 h are null.

| Field | Accepted |
|---|---|
| `params.request_id` | text or number; required |
| `params.static_id` | text or number |
| `params.time_generated` | ISO date and time, or Unix seconds; required |
| `params.units` | `kgs` or `lbs`, any case; otherwise every mass is null |
| `origin`, `destination` `.icao_code` | text; required |
| the same, `.plan_rwy` | text or number |
| the same, `.pos_lat`, `.pos_long` | number or numeric text within bounds |
| `alternate` | `[0].icao_code`, or a single object; an empty list is null |
| `atc.callsign`, `aircraft.icaocode`, `aircraft.reg` | text |
| `general.icao_airline`, `flight_number`, `route` | text or number |
| `general.initial_altitude` | number or numeric text, feet |
| `times.est_out/off/on/in`, `sched_out/in` | ISO date and time, or Unix seconds |
| `times.orig_timezone`, `dest_timezone` | `+HH:MM:SS` ahead of UTC, `-` behind; 12 hours behind to 14 ahead. Whether summer time is in it is not proven, so either is taken |
| `times.est_time_enroute`, `taxi_out` | seconds (number or text) or `H:MM:SS` |
| `fuel.plan_ramp`, `plan_takeoff`, `plan_landing`, `enroute_burn` (the trip fuel) | number or numeric text |
| `weights.pax_count` | number or numeric text, 0 to 9999 |
| `navlog` | a list, or `{ "fix": [...] }` |
| `navlog[].ident`, `pos_lat`, `pos_long` | text, numbers within bounds; a fix lacking one is skipped |
| `navlog[].altitude_feet`, `fuel_totalused` | number or numeric text |
| `navlog[].time_total` | seconds or `H:MM:SS` |
| `navlog[].wind_dir`, `wind_spd` | number or numeric text, 0 to 360 and 0 to 500 |
| `prefile.vatsim.link` | text, checked by `FilingLink` |

The filing link of each plan carries an invented flight plan (`raw=`) that agrees with that plan; a test reads every one.
