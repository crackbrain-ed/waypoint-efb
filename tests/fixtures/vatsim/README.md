# Invented VATSIM answers

Every value here is made up: the VATSIM ID 9000001, callsigns `XAMPLE1`, `XAMPLE2` and `XOTHER9`, airports `XEXA` to
`XEXC`, controllers and ATIS texts. The shapes follow the data feed, the ATIS list and the member's flight plans of
`integrations.md` section 3.

The fake source serves them on `script.jsonl`, in seconds since Start was pressed: nothing filed; at 40 s the filing
(made after the plan's 10:00:30Z); at 100 s the pilot is connected; at 3600 s disconnected. The feed is stamped with
the time it is read.

`history-{name}.json` answers the reading of the pilot's past sessions (`--vatsim-history <name>`, default `normal`):
`flightplans`, `stats` and `history` are bodies as VATSIM sends them. `delaySeconds` holds every answer back,
`answer` ("403" or "timeout") is given instead of one (history pages from `fromOffset`, or every request without it),
and `times` repeats the sessions backwards, a day apart, with new ids.

| Name | What it does |
|---|---|
| `normal` | Sessions with and without a filing, a controller session, an unfinished one, a double, and one that overlaps flight `XMP139` of the `full` example logbook |
| `empty` | No session |
| `refused` | 403 from offset 100 |
| `slow` | Each answer after 3 s, no answer from offset 200 |
| `wrong-shape` | The history holds no list |
| `very-long` | 6,000 sessions |

In `connected.json` the position `SUEO_FSS` is online: the outline of that name lies over the invented airports, so the
example flight shows "you are likely in it".

`taken.json` is for a test: another member is online as `XAMPLE1`, the plan's callsign, and the pilot is not.

With `--vpilot-drop` and `--drop-plan`, the feed after the reconnect is `connected-no-plan.json` (until wayPoint files again),
`connected-other-plan.json`, the script's own, or no answer.

The lines for filed, connected and disconnected carry a `step` name. With the matching switch on, such a line applies 5 s
after wayPoint's own press on the invented filing page, or after the scripted vPilot's event, and not at its time. The
filing is then stamped with the time of the press.

`events.json` is an invented answer of the public events feed (`my.vatsim.net/api/v2/events/latest`), dated into the
example flight's day: a fly-in at XEXB on now, one at XEXD starting at 11:50Z, one at the made-up XQQA that no airline
flight reaches, one tomorrow, and an entry that can't be read. `places.json` gives the invented airports a place on the
events map; the addresses in the links are `example.com`.
