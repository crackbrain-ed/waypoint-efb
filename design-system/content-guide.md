# wayPoint EFB: content guide

Design system, day one. Draft 3, 14 December 2026 (after owner review round 3: no long dashes, differences in words, airport names, stage line, city cards, icons, benefit lines, interaction states; see §13 to §20). Applies to every user-facing string in `src/strings`. Built from [product-review.md](../product-review.md), [design-flows.md](../design-flows.md) and [technical-plan.md](../technical-plan.md) sections 4 and 12. Components are built in [components.css](components.css) and shown in [gallery.html](gallery.html).

## 1. The default is no help text

Add help only when the place passes the **required test**. Without the text, a mid-level pilot would:

| # | Fails because they would… |
|---|---|
| R1 | not know what to type, or where to find it |
| R2 | read a state wrongly: not connected as a fault, stale as ok, frozen as broken |
| R3 | trigger something whose effect they cannot predict: it changes another tool, cannot be undone, or stores a secret |
| R4 | not know where a value came from or how old it is |

Before writing help, try in order: a better label, a unit, a status word, a visible value. Help text is the last fix, not the first.

## 2. Which component

| Situation | Component | Max length |
|---|---|---|
| Label, value and status already say it | **None** (default) | 0 |
| Icon-only control (desktop) | Tooltip | 40 characters, 1 to 4 words |
| Text cut off by layout (desktop) | Tooltip with the full text | the full text, 2 lines |
| Abbreviation or term shown short at the current Detail level ("Once" in §11), first use per screen | Term (`wp-term`): dotted underline, opens an InfoPopover on click, tap, Enter or Space. Desktop and touch alike, never hover-only | popover 160 characters |
| A concept the label cannot carry | InfoPopover | 160 characters, 2 sentences |
| What to enter, where to find it, what it is used for, privacy | FieldHelp | 90 characters, 1 sentence (or 2 short) |
| The input has a problem the pilot can fix (format, not found) | FieldHelp, error state: amber (the mismatch tone) with its icon, under the help | 80 characters: what is wrong, then the fix |
| A service didn't answer while checking a field | FieldHelp, notice: neutral, with Retry in the line; the field is not marked invalid | 80 characters + Retry |
| A limit or consequence inside a panel (check skipped, values frozen, PC only) | InlineNote | 90 characters, 1 sentence, 1 line |
| The pilot should know something now | Callout, info | title 48 + body 140 characters, 1 action |
| The pilot must act (sign-in expired, connect in a tool) | Callout, needs you | title 48 + body 140 characters, 1 action |
| A step or script failed and the run is paused | Callout, danger | title 48 + body 140 characters, Retry and Skip step |
| Two sources disagree | Callout, mismatch | title 48 + values line + body 100 characters, 1 action |
| Nothing to show yet | EmptyState | title 40 + body 120 characters, 1 action |
| Not help, same rules: action result | Toast | 60 characters |
| Not help, same rules: changes another system or cannot be undone | Confirmation sheet | title 48 + body 160 characters |

Never two help components on one element. Never help that repeats another string on the same screen. At most one InfoPopover per card and one Callout per panel; needing more means the design is the problem.

## 3. Hard limits

| Component | Length | Lines | Form | End punctuation | Links |
|---|---|---|---|---|---|
| Tooltip | 40 ch (full text if truncation) | 1 (2) | fragment | none | none |
| InfoPopover | optional title 30 ch; body 160 ch | ≤ 4 at 280 px | 1 or 2 sentences | period | at most 1, text names the destination |
| FieldHelp | 90 ch | ≤ 2 | sentence | period | none |
| FieldHelp error (amber) | 80 ch | ≤ 2 | sentence | period | none |
| FieldHelp notice (neutral) | 80 ch | ≤ 2 | sentence | period | 1 Retry button |
| Term popover | title 30 ch; body 160 ch | ≤ 4 at 280 px | 1 or 2 sentences | period | none |
| InlineNote | 90 ch | 1 at desktop width | 1 sentence | period | at most 1 trailing action button |
| Callout | title 48, body 140 | title 1, body ≤ 3 | title fragment, body sentences | title none, body period | 1 action button |
| EmptyState | title 40, body 120 | title 1, body ≤ 3 | same as Callout | same | 1 action button |
| Button | 24 ch, 1 to 3 words | 1 | verb first | none | none |
| Status pill | 18 ch | 1 | fragment | none | none |
| Toast | 60 ch | 1 | sentence or fragment | period only if 2 sentences | 1 action at most |

Counts include spaces. Variables count at their longest realistic value (`LBSF to EDDF`, `Active Sky`, `12,300 kg under the plan`).

## 4. Writing rules

| Topic | Rule | Example |
|---|---|---|
| Case | Sentence case everywhere: titles, buttons, tabs, pills | "Fetch latest", not "Fetch Latest" |
| Names | Keep each product's own case, even at the start of a sentence. The tracker is "vAMSYS Pegasus" in tool lists, steps and the rack; the file name `Pegasus.exe` stays as it is | wayPoint, SimBrief, vPilot, Any2GSX, efbX, vAMSYS, vAMSYS Pegasus, GSX, MSFS, VATSIM |
| Person | "You" is the pilot. The app is "wayPoint", never "we", "our" or "I" | "wayPoint checks it against your plan." |
| Tense | Present for states, past for events, imperative for actions | "Running" · "vPilot didn't start." · "Retry" |
| Voice | Active; the tool or the pilot is the subject | "SimBrief didn't answer." |
| Contractions | Yes | don't, can't, didn't, isn't |
| Buttons | Verb first; say what happens, with the figure when there is one | "Accept 6,300 kg under", not "OK" |
| Separators | Middle dot with spaces between facts | "SimBrief · made 2 h ago" |
| Dashes and minus | None, anywhere: no en dash, no em dash, no minus sign. Restructure the sentence instead (a middle dot, a full stop, "to", a word). An empty table cell is "None" or left empty | "Since 20:16Z · resumed 20:55Z" |
| Routes | "to" between the codes in text; as a label, the Route component (§14) | "LBSF to EDDF" |
| Ranges | "to" with spaces, in times and numbers alike | "20:47Z to 20:49Z", "5 to 10 s" |
| Differences | In words, never signed (§13) | "6,300 kg under the plan" |
| Ellipsis | One character "…", only for something in progress | "Checking…" |
| Exclamation marks | Never | |
| Question marks | Only in a title that asks the pilot to choose | "Who loads fuel and boards?" |
| UI names in text | Exact label, no quotes | "Choose Retry." |
| Codes | Airports, callsigns, flight numbers, frequencies in Geist Mono, upper case, never translated | `LBSF`, `BAW123` |

## 5. Numbers, units and time

| Kind | Format | Example |
|---|---|---|
| Thousands and decimals | Comma, point; invariant whatever the Windows locale | 8,400 kg · 0.4536 |
| Number and unit | One space | 3,200 ft · 112 nm · 250 kt · 180 fpm |
| Weight | `kg` or `lb`, never kgs/lbs. One unit per context; a converted value carries a "converted" tag with an InfoPopover giving the original | 8,400 kg `converted` |
| Altitude | ft; flight level without a space | 3,200 ft · FL350 |
| Distance, speed, vertical speed | nm, kt, fpm; a vertical speed says its direction in words | 112 nm · 250 kt · 180 fpm down |
| Time of day | UTC first, 24 h, `Z` with no space; local second in muted text (hidden at Expert). **Never seconds**, anywhere: rows, dialogs, logs shown to the pilot | 20:47Z · 22:47 local (not 20:47:05Z) |
| Date | Day, short month; year only if not this year | 13 Dec · 13 Dec 2025 |
| Duration | Units spelled short, spaces. Hours and minutes always carry both units, minutes with two digits: "1 h 05 min", never a bare "1 h 05 min". Under an hour: "42 min". As a large value: large 1, small h, large 05, small min, the unit letters set like every other unit (round 6) | 12 s · 42 min · 1 h 05 min · in 1 h 05 min |
| Time types | Always named; never "arrival" or "time" alone | Off blocks · Take-off · Landing · On blocks |
| Stage times (Flight record) | Each done stage shows the one event that started it, named the same way every time: Taxi out "Off blocks 19:42Z", Climb "Take-off 19:55Z", Cruise "Top of climb 20:16Z", Descent "Top of descent 21:36Z", Taxi in "Landing 22:01Z", On stand "On blocks 22:05Z". Stages without such an event (Prepare, Approach, Debrief, a repeat) read "Started {time}". The current stage reads "Since {time}"; upcoming ones "Planned {event} {time}" when the plan has it. There is no pushback time | Prepare · Started 19:08Z |
| Never shown | Anything wayPoint would have to compute: take-off or landing performance, CG, trim, reserves. The only derivation allowed is arithmetic on values already shown with their source, with the basis stated (§6) | |

## 6. Source and age

Every figure has a value, a source and an age (product rule "Data responsibility").

| Case | Pattern | Example |
|---|---|---|
| Source name | The tool the pilot knows, never the protocol. "Aircraft" for values read from the aircraft in the sim | SimBrief · Aircraft · VATSIM data · Any2GSX (not "SimConnect") |
| Document (plan, booking) | made / booked + age | SimBrief · made 2 h ago |
| Live reading | age since last read | Aircraft · just now |
| Observation (ATIS) | observed + UTC time | ATIS · observed 21:20Z |
| Age steps | < 60 s: "just now" · < 60 min: min · < 24 h: h · older: date and time | just now · 40 min ago · 2 h ago · 13 Dec, 21:14Z |
| Stale | Greyed, pill "Stale", age kept, one action | Stale · made 14 h ago · Fetch latest |
| Disagreement | Reference first, live second, then the difference in words (§13). Never name a winner | Plan 8,400 kg · Aircraft 2,100 kg · 6,300 kg under the plan |
| Derived by wayPoint | Source "wayPoint" plus the basis: which shown, sourced value and what arithmetic. Only arithmetic on shown, sourced values; never a model or estimate. Never credit the derived value to the tool its input came from | Alert on this PC 21:26Z · wayPoint · 10 min before top of descent in the SimBrief plan |
| Difference | A derived value too. The words carry the basis ("under the plan"), so there is no formula line | 6,300 kg under the plan |
| Sim paused or silent | Every row and tile whose value comes from the sim (Aircraft, MSFS, the aircraft row in the rack) turns stale: grey, clock icon, the age, the word "Stale" on its own line. Never a green tick on old data. Values from other sources keep their state | Aircraft · 6 min ago · Stale |
| Unknown | A value that cannot be read says what is missing and why, or shows the plan value tagged "plan". Never a guess. The words: With the plan · From your booking · After landing · Once vAMSYS is read; VATSIM not read · SimBrief not read · Sim not answering; Not recorded; wayPoint doesn't read fuel yet; Not enough flights yet; Not on the plan · Not in vAMSYS's list. "Not known" with the reason where no other fits. In a table without room a dash, with the words as title and for a screen reader. With the question-mark icon (not the plug: the plug means not connected) | VATSIM not read · VATSIM has not answered. |
| Plan age in a table | Once, in the Plan column header; the cells under it carry no source | Plan · SimBrief · made 29 min ago |
| Banned | "now", "live", "current" without an age | |

## 7. Status words

Colours follow the tokens: green means ok only, violet means needs you, amber means doesn't match (and a field problem the pilot can fix), red means a failed launcher step, script or plugin and nothing else, grey is neutral. Every status has a word or a mark, and one that needs the pilot, waits or failed has both; colour is never the only signal. **A word or a check, never both:** a status word (Saved, Found, Signed in, Running, Tracking, Dispatched, Copied) stands without a check, ok icon or tick. A list of steps or asks keeps its check, in the place of the step's number or marker: beside it there is no "Done", only what says more (Booked, Plan read, a time), and the mark carries "Done" for a screen reader (hidden text or the picture's spoken name). One exception: SimBrief's proof line in first run ("Latest plan there: …") keeps its ok icon, because the icon says the name is right and the words say only which plan was found. Times are written 19:40Z, capital Z, without seconds. A time stands only where the pilot acts on it or plans with it (a countdown with its press, "It can ask again at 10:04Z"): how often wayPoint looks, saves or asks is never said, and a wait says what it waits for and who acts next, without seconds.

| Status | Colour | Pill | Second line or action | Never say |
|---|---|---|---|---|
| Ok, check | green | Matches | source · age | Correct, Good, Valid |
| Ok, program | green | Running | | Active, Live |
| Ok, account | green | Connected | latest item · age | Online |
| In progress | neutral grey (not the accent: it must not look pressable), static loader icon, no animation | Starting… / Checking… | after its limit, becomes failed or "No answer" | Loading, Please wait |
| Needs you | violet | Needs you | what to do, where: "Connect in vPilot" | Action required, Warning |
| Mismatch | amber | Doesn't match | both values and the difference | Wrong, Error, Mismatch |
| Not connected | grey state line and plug icon, no warning icon; the tool name keeps the full text colour | Not connected | its benefit line (§17) + Connect | Error, Missing, Failed, Offline, Disconnected |
| Not set up | grey | Not set up | Connect | Not configured |
| Failed, program | red | Didn't start / No answer | the run pauses: Retry and Skip step | Failed, Crashed, Fatal |
| Failed, plugin | red | Failed | the reason, then what wayPoint does meanwhile (set.plugins.failed) | Crashed, Fatal, Error |
| Failed, script | red | Failed | the run pauses: Retry and Skip step | Crashed, Fatal, Error |
| In progress in another tool | neutral, hourglass, with a count | Fuel · 2,100 of 8,400 kg | "in {Any2GSX}" + Open {Any2GSX}. Load fuel and board stays here until the fuel check passes | Waiting, Stuck |
| Broken connector | grey | Not answering | "since 21:02Z · Retrying" | Down, Dead |
| Sign-in expired | violet (needs you) | Sign in again | Sign in | Unauthorized, 401 |
| Stale | grey, clock icon | Stale | age + Fetch latest; a sim-sourced row: "{state} · {age} · Stale" | Old, Outdated |
| Paused (sim) | grey, pause icon | Paused | "since {20:46Z}" | Frozen, Stopped |
| Sim silent | grey, clock icon | No data | "no data for {6 min}" | Lost, Disconnected |
| Not known | grey, question-mark icon | Not known | the reason: "no answer for {2 min}" | Unknown, Error |
| Off (sim not running, nav-rail foot) | grey, power icon | Off | | Not running, Closed |
| Accepted | neutral | Accepted | "Not counted in readiness" | Ignored, Overridden |
| Frozen | neutral | Saved at pushback | | Locked |
| Tool not owned | | (hidden, no text) | | anything |

Launcher rule: a step that needs you does not hold up later steps unless a later step is set to wait for it. "Waits for" always names the step, never its number: "waits for Connect to VATSIM". A failed step pauses the run and offers Retry and Skip step.

**Tool count** (header strip, tools sheet head): `{n} of {m} running`, or `{m} running` when all are. m is the owned tools that are set up; n is those of m that are ok now (Running, Loaded, Connected). Stale, paused, starting, not known, didn't start and not running count in m, not in n. The optional vAMSYS sign-in is never counted and never named after the count; it is not in the tools list at all. It appears only on the Connections page, as one quiet line: "Optional. Available when your airline enables it." (round 6; spec 6.4). Tools not owned are not mentioned. (Round 4; round 3 wrote "9 of 9 running · vAMSYS not connected".)

**Rack second lines**, one pattern per kind:

| Kind | Pattern | Example |
|---|---|---|
| Sim, program | {state} · since {time} | Running · since 19:14Z |
| Network client | On {network} as {callsign} · since {time} | On VATSIM as DNV418 · since 19:19Z |
| Aircraft | {state} · {registration} · {age} | Loaded · XA-DNA · just now |
| Account, data feed | Connected · {latest item} {age} | Connected · plan made 29 min ago · Connected · read just now |
| Another tool working | {what} · {count} | Fuel · 2,100 of 8,400 kg |
| Flight recorder | Recording · saved {age} / Starts at engine start / Waiting for sim data · saved to {time} | Recording · saved just now |

**Header network badge**: a state read from VATSIM data, never a bare network name. "On VATSIM" (green, globe) · "Not on VATSIM" (grey, plug) · "Offline flight" (grey, globe) · "Away, offline since {20:31}Z" (grey, cup) · "VATSIM · not read" (grey, question mark).

**Nav-rail foot**: sim name, then one word: Running · Starting… · Paused · No data · Off · Didn't start.

"Not connected" is grey, carries Connect and names what connecting would add, in the tool's benefit line (§17). It is never counted as a problem in a readiness total.

## 8. Tooltip rules

| Rule | Detail |
|---|---|
| Use only for | Icon-only controls; text cut off by layout; abbreviations shown short |
| Never for | Essential information; anything the pilot must read to act; form fields (use FieldHelp); disabled controls (say why in an InlineNote); status pills; interactive content |
| Delay | Opens 500 ms after hover; instant when moving to a neighbouring trigger within 300 ms; instant on keyboard focus |
| Stays open | While the pointer is on the trigger or the tooltip; never closes on a timer |
| Closes | Esc, blur, pointer leaving both trigger and tooltip |
| Position | Above, flips when there is no room; never covers the trigger |
| Screen readers | Icon-only control: the tooltip text is the control's `aria-label`; the tooltip itself is `aria-hidden`. Abbreviation: expansion via `aria-describedby`. Truncated text: the full text stays in the DOM; the tooltip is `aria-hidden` |
| Touch (`hover: none`, the tablet) | No tooltips. Icon-only controls show a visible text label (or become text buttons). Abbreviations and terms are a Term (`wp-term`): dotted underline, 44 px tap target, opens an InfoPopover; the same component on desktop. Truncated text wraps to 2 lines, then the row opens its detail. Long-press is never the only way |

**Other components, in one line each.**

| Component | Behaviour |
|---|---|
| InfoPopover | "i" glyph in a 44 px target, `aria-label` "About {term}", `aria-expanded`; opens on click, tap, Enter or Space; non-modal; Esc or outside click closes and returns focus |
| Term | `wp-term` button inside the sentence, `aria-expanded`, `aria-controls` the popover; opens on click, tap, Enter or Space, never on hover alone. First use per screen only; later uses are plain text |
| FieldHelp | Always visible below the field, linked with `aria-describedby`. Errors (amber) appear on blur or submit, never while typing; set `aria-invalid`. A service that didn't answer is a neutral notice with Retry; no `aria-invalid` |
| InlineNote | Muted text, optional info glyph, no live region, not dismissible |
| Callout | Info: `role="status"`. Needs you and mismatch: announced politely once when they appear, not on every recheck. Disappears by itself when the state clears |
| EmptyState | Heading, why it is empty, one action. Never "No data" |

## 9. Voice

| Do | Don't |
|---|---|
| Plain, calm, direct | Jokes, "Oops", "Awesome", emoji |
| State what happened, then the one next step | "Something went wrong", error codes |
| Name the tool | "A service", "the integration" |
| Say what wayPoint does and does not do | "Smart", "seamless", "magic", "powerful" |
| Describe the situation | Blame: "You entered…", "You forgot…" |
| State rules as facts | "may", "might", "should" for wayPoint's own behaviour |

**Error pattern:** `{Tool} {what happened}. {One next step}.` Example: "SimBrief didn't answer. Check your internet connection and retry."

## 10. Banned patterns

| Pattern | Example | Fix |
|---|---|---|
| Restating the label | FieldHelp "Enter your SimBrief username" | Delete it, or say where to find the value |
| Filler | "Please note that", "Note:", "Simply", "Just", "Easily" | Delete the filler |
| Explaining the obvious | Tooltip "Settings" on a labelled Settings button | Delete |
| Wall of text | Two paragraphs in a popover | One sentence; the rest goes to the docs |
| Help hiding a design problem | InfoPopover explaining the mode "Verify-only" | Rename: "Another tool does this" |
| Blame | "You entered an invalid ID" | "Use the number only, for example 1234567." |
| Vague error | "Error 503", "Something went wrong" | "VATSIM data not answering since 21:02Z. Retrying." |
| Fault words for not connected | "VATSIM: error", red dot | "Not connected · Connect to check callsign" |
| Picking a winner | "Aircraft fuel is wrong" | Both values and the difference |
| Number without age | "Wind 240/12 now" | "ATIS · observed 21:20Z" |
| Promise the plan rules out | "Your phone gets the alerts" | "Alerts appear on this PC." |
| Tooltip as the only source | Fuel reserve only in a hover | Visible text, or an InfoPopover |
| "Are you sure?" | Confirmation titled "Are you sure?" | Name the action and its consequence |
| "Click here" | "Click here to connect" | "Connect SimBrief" |
| Generic button | OK, Yes, Submit | A verb that says what happens |
| Double help | FieldHelp and InfoPopover saying the same | Keep one |
| Undefined abbreviation | "ZFW" at Guided | Follow the glossary |

## 11. Glossary

Detail levels (Settings → Display) swap labels only. **Plain**: shown as is at that level. **Once**: written out on first use per screen, short afterwards; the first use is a Term (`wp-term`) that opens an InfoPopover. No hover-only tooltips for terms. **Expanded**: always written out, short form small beside it.

| Term | Means | Guided | Standard | Expert | Used in |
|---|---|---|---|---|---|
| MSFS 2020 / 2024 | Microsoft Flight Simulator | Expanded | Plain | Plain | welcome, settings |
| SimBrief, vPilot, GSX, Any2GSX, efbX, vAMSYS, vAMSYS Pegasus, Fenix | Product names | Plain | Plain | Plain | everywhere |
| VATSIM | Online network with live controllers | Once | Plain | Plain | accounts, readiness, away |
| CID | VATSIM member number | Expanded ("VATSIM member number") | Once ("VATSIM ID (CID)") | Plain | accounts, settings |
| EFB | Electronic flight bag: the aircraft's own tablet | Expanded ("aircraft's tablet") | Once | Plain | fuel and boarding, flows |
| Block fuel | Fuel the plan loads for the whole flight | Expanded ("fuel to load") | Plain | Plain | readiness |
| FOB | Fuel on board now | Expanded | Expanded | Plain | readiness |
| ZFW | Zero-fuel weight: aircraft and load without fuel | Expanded | Once | Plain | readiness |
| Callsign, booking, pushback, diversion | | Plain | Plain | Plain | readiness, flight |
| Filed plan | The plan as sent to VATSIM | Once | Plain | Plain | readiness |
| Tracker | The airline's flight-tracking program (vAMSYS Pegasus) | Once | Plain | Plain | readiness, away, debrief |
| TOD | Top of descent | Expanded | Once | Plain | away mode |
| Z | UTC, the time used in aviation | Once, local time always beside it | Plain, local beside it | Plain, local hidden | everywhere |
| ICAO airport code | `LBSF` | Code + airport name (§14) | Code + airport name (§14) | Code + airport name; code alone inside a sentence | everywhere |
| ATIS | Airport information broadcast: runway and weather | Expanded | Once | Plain | runway change |
| Off blocks / on blocks | Left / reached the stand | Expanded ("left the stand") | Once | Plain | flight, debrief |
| Go-around | Aborted landing, climbing away | Once | Plain | Plain | flight, debrief |
| FL | Flight level | Expanded ("35,000 ft (FL350)") | Plain | Plain | flight |
| nm, kt, fpm | Nautical miles, knots, feet per minute | Once | Plain | Plain | flight, debrief |
| kg, lb, ft | | Plain | Plain | Plain | everywhere |
| exe.xml | The sim's auto-start file | "the sim's auto-start file" | "the sim's auto-start file (exe.xml)" | exe.xml | flows |
| Webhook | Link that forwards alerts to ntfy, Pushover or Discord | Once | Once | Plain | settings, alerts |
| Scenario | The kind of flight the pilot picks on Start: vAMSYS online on VATSIM, vAMSYS offline, SimBrief and VATSIM, SimBrief offline, Free flight | Plain | Plain | Plain | Start, first run, Flows |
| Flow | The tools behind a scenario and the order wayPoint works them in. Never the thing the pilot picks | Plain | Plain | Plain | Flows, editor |
| Step, connection, ask, readiness, away mode, interrupted | wayPoint's own terms | Plain | Plain | Plain | everywhere |
| SimConnect | | never shown outside diagnostics | | | |

## 12. Copy inventory, first release

Why = the required-test reason (R1 to R4), or S = the one-line clarification a first-run step has by spec (product-spec 3). `{}` = variable. Anything not listed gets no help text.

**First run**

Rewritten in round 8: the first-run strings are in section 25. The accounts wizard they replaced is in `archive/onboarding-wizard.md`.

**Flows list and launcher run (Prepare sheet)**

| Key | Place | Component | Text | Why |
|---|---|---|---|---|
| flows.exexml | Flows list, footer | InlineNote | wayPoint never edits the sim's auto-start file (exe.xml). | R3 |
| home.start | Home, under Start flight | InlineNote | Starting the flight runs your flow, {Airline on VATSIM}. | R3 |
| launcher.confirm | Start confirmation sheet | Confirmation sheet | **Start {5} programs?** · {GSX, Any2GSX, vPilot, vAMSYS Pegasus, Active Sky}, in this order. Each one is checked before the next starts. | R3 |
| launcher.step.otherTool | Step done by another tool | InlineNote (row) | Done in {Any2GSX}. Verified when the fuel check passes. | R3 |
| launcher.step.needsYou | Step only the pilot can do | InlineNote (row) | Connect in vPilot. Ticked when VATSIM data shows you. | R2 |
| launcher.step.failed | Step did not start | Callout, danger | **{vPilot} didn't start** · No window came up. Start it yourself and the run continues, or retry. · Retry · Skip step | R2 |
| launcher.script.failed | Script ended with an error | Callout, danger | **{audio-profile.ps1} failed** · It ended with an error after {2 s}. · Retry · Skip step | R2 |
| launcher.run.paused | Under a failed step, only when no Now card shows the failure | InlineNote (row) | The run is paused at this step. | R2 |
| launcher.step.skip | Failed step, secondary | Button | Skip step | |
| launcher.step.waitsFor | Pending step set to wait | Row second line | Pending · waits for {Connect to VATSIM} | R2 |
| launcher.step.otherToolProgress | Step in progress in another tool | Row second line | Fuel · {2,100} of {8,400 kg} · in {Any2GSX} | R2 |
| actionBar.next | Action bar, left | Ask (round 4) | See §21 | R4 |
| actionBar.openTool | Action bar primary, next thing happens in a tool wayPoint started | Primary button | Open {Any2GSX} | |
| actionBar.inSim | Action bar, next thing happens in the sim (no primary) | Quiet line | {Push back in the sim}. wayPoint follows from there. | R4 |
| actionBar.failed | Action bar, a step failed | Quiet line | {vPilot} didn't start. Retry it, or skip the step. | R4 |
| actionBar.silent | Action bar, sim sends no data (no primary) | Quiet line | Check MSFS. wayPoint picks up when it sends data again. | R4 |
| rack.count | Strip and tools sheet head | Text | {9} running · {7} of {9} running | R4 |
| rack.stale | Sim-sourced rack row, sim silent | Row second line | {Loaded · XA-DNA} · {6 min} ago · Stale | R2 |
| rack.paused | Sim row, sim paused | Row second line | Paused · since {20:46Z} | R2 |
| rack.recorder.waiting | Recorder row, sim silent | Row second line | Waiting for sim data · saved to {20:46Z} | R2 |
| header.network.online | Flight header badge | Badge, ok | On VATSIM | R2 |
| header.network.notConnected | Flight header badge | Badge, neutral | Not on VATSIM | R2 |
| header.network.offline | Flight header badge, offline flight | Badge, neutral | Offline flight | R2 |
| header.network.unknown | Flight header badge, VATSIM data didn't answer | Badge, neutral | VATSIM · not read | R2 |
| nav.sim.* | Nav-rail foot, under the sim name | Text | Running · Starting… · Paused · No data · Off · Didn't start | R2 |
| sim.silent | Banner, sim sends no data | Banner, neutral | **MSFS isn't sending data** · since {20:46Z}. Aircraft values below stopped at that moment. | R2 |
| launcher.step.changed | Pinned program file changed | Callout, needs you | **{vPilot.exe} has changed** · It isn't the file you added. If you updated {vPilot}, trust the new file. · Trust new file | R3 |

**Flow editor, `/flows/:flowId`**

| Key | Place | Component | Text | Why |
|---|---|---|---|---|
| editor.copy | Editing a predefined flow | InlineNote | Your changes are saved as your own copy. The original stays in the list. | R3 |
| editor.addProgram.help | Add a program | FieldHelp | Runs without admin rights. If the file changes, wayPoint asks before starting it. | R3 |
| editor.pcOnly | Editor opened on a tablet | InlineNote | Flows can be changed only on the PC. | R2 |
| editor.remove | Remove step (icon) | Tooltip | Remove step | |
| editor.drag | Drag handle (icon) | Tooltip | Drag to reorder | |
| editor.waitFor | Opened step, checkbox | Choice | Wait for {Connect to VATSIM} before starting | |
| editor.waitFor.help | Under that checkbox | Choice help | Without this, the step starts even while an earlier step needs you. | R2 |

Step modes need no help because their labels say it: Starts automatically · Asks me first · I do this · Another tool does this.

**Prepare and readiness, `/flights/:id/prepare`**

| Key | Place | Component | Text | Why |
|---|---|---|---|---|
| ready.notConnected | Row, tool owned, not connected | InlineNote (row) + benefit line | Connect {vAMSYS} to check {the booking}. · Connect · {benefit line, §17} | R2 |
| ready.mismatch.fuel | Fuel row differs | Callout, mismatch | **Fuel doesn't match the plan** · Plan {8,400 kg} · Aircraft {2,100 kg} · {6,300 kg under the plan} · Load fuel in {Any2GSX}, then wait for the next check. · Accept {6,300 kg under} | R4 |
| ready.mismatch.callsign | Callsign row differs | Callout, mismatch | **Callsign doesn't match the booking** · Booking {ABC482} · VATSIM {ABC428} · Reconnect in vPilot with the booked callsign. · Accept difference | R4 |
| ready.planHeader | Readiness matrix, Plan column header | Header sub-line | {SimBrief} · made {29 min} ago | R4 |
| ready.summary | Above the matrix | Text | {4} of {5} match · {1} doesn't match · {vAMSYS} not connected, not counted | R2 |
| ready.recheck | Beside the check summary | Ghost button, never primary | Recheck now | |
| ready.folded | Tablet, matching checks folded | Disclosure | {4} checks match · Show | |
| ready.accepted | Accepted row | InlineNote (row) | Accepted difference. Not counted in readiness. | R2 |
| ready.noAnswer | Check over 15 s | InlineNote (row) | No answer from {VATSIM data}. wayPoint keeps asking. | R2 |
| ready.noPlan | Readiness, flight without a plan | InlineNote | No plan attached, so fuel and weight aren't checked. | R2 |
| ready.frozen | After pushback | InlineNote | Checks stopped at pushback and were saved with the flight. | R2 |
| ready.converted | "converted" tag on a weight | InfoPopover | {Fenix} reports {18,519 lb}. Converted at 1 lb = 0.4536 kg. | R4 |
| ready.abbr | ZFW, FOB (per glossary level), first use per screen | Term (`wp-term`) + InfoPopover | Zero-fuel weight · Fuel on board | R1 |
| ready.oldestBooking | Prepare and New flight | Callout, needs you | **vAMSYS Pegasus will fly {BAV204} first** · It always takes your oldest booking. Cancel {BAV204} in vAMSYS if you won't fly it. · Open in vAMSYS | R3 |

**In flight and away mode**

| Key | Place | Component | Text | Why |
|---|---|---|---|---|
| away.offline | Step-away sheet, offline | InlineNote | wayPoint pauses the sim at top of descent and alerts this PC. Only you can unpause. | R3 |
| away.online | Step-away sheet, on VATSIM | InlineNote | On VATSIM wayPoint never pauses. It alerts this PC 10 min before top of descent. | R3 |
| away.alert | Now card value, on VATSIM | Sourced value, derived | Alert on this PC {21:26Z} · wayPoint · 10 min before top of descent in the SimBrief plan | R4 |
| flight.nothingNeeded | Now card title, cruise | Title | Nothing needs you until top of descent | |
| actionBar.cruise | Action bar, cruise | Quiet line | No ask is open. The next one comes on stand at {EDDF}. | R5. Never an invitation to leave; away mode is under More |
| away.30min | Step-away sheet, on VATSIM | InlineNote | VATSIM limits unattended time to 30 min. Disconnect if you'll be away longer. | R3 |
| away.tracker | Step-away sheet, offline, tracker running | Callout, info | **{vAMSYS Pegasus} is running** · Some airlines penalise pauses. Check your airline's rules before you step away. | R3 |
| away.pauseRefused | Pause asked while online | Callout, info | **No pause on VATSIM** · The network doesn't allow pausing without a controller's permission. You get an alert instead. | R3 |
| away.paused | Sim paused at top of descent | Callout, needs you | **Sim paused at top of descent** · Unpause in the sim when you're back. · I'm back | R2 |
| flight.report | Now card after landing; diversion | Now card instruction | Check your report on the airline site. (Pegasus sends it at shutdown; wayPoint opens the page. Round 6: "files your report" is gone.) | R3 |
| flight.runwayChange | Arrival advisory | Callout, needs you | **{EDDF} now landing {07R}** · ATIS {07R}, observed {21:20Z} · Plan {25L}. Re-brief in the aircraft. | R4 |
| alerts.webhook.help | Settings → Alerts, webhook field | FieldHelp | Optional. Sends alerts to your ntfy, Pushover or Discord as well as this PC. | R1, R3 |

**Crash and resume**

| Key | Place | Component | Text | Why |
|---|---|---|---|---|
| resume.note | Recovery sheet, under the buttons | InlineNote | Resume waits for the sim and aircraft. The gap is marked in the recording. | R3 |
| resume.endConfirm | End as incomplete | Confirmation sheet | **End {LBSF to EDDF} as incomplete?** · It stays in your logbook as incomplete. You can't resume it afterwards. | R3 |
| resume.home | Home, flight left interrupted | Callout, needs you | **A flight was interrupted** · {LBSF to EDDF} stopped at {20:47Z} in {Cruise}. Resume it or end it as incomplete. · Resume or end | R2 |
| resume.title | Recovery sheet title | Dialog title | {MSFS} stopped at {20:47Z} | |
| resume.position.help | Recovery sheet, "Position now" not known | Sourced value, unknown | MSFS isn't running | R2 |
| resume.silent | App restarted, sim continued | Toast | Resumed. {2 min} not recorded. | R4 |

**Settings → Connections, `/settings/connections`**

| Key | Place | Component | Text | Why |
|---|---|---|---|---|
| conn.ownedOnly | List footer | InlineNote | Only tools found on this PC are listed. Scan again after installing one. | R2 |
| conn.secrets | Above sign-in rows | InlineNote | Sign-ins stay on this PC, encrypted by Windows. They're never sent to a tablet. | R3 |
| conn.simbrief / conn.vatsim | Same fields as the wizard | FieldHelp | Same keys as accounts.* (one component) | R1 |
| conn.vamsys | vAMSYS row | InlineNote | Read-only. wayPoint reads bookings; it never books or cancels. | R3 |
| conn.any2gsx | Any2GSX row | InlineNote | Set it up in Any2GSX. wayPoint only reads what it reports. | R3 |
| conn.disconnect | Disconnect an account | Confirmation sheet | **Disconnect {vAMSYS}?** · wayPoint deletes the sign-in from this PC. Bookings already read stay with your flights. | R3 |
| settings.setupAgain | Settings → Reset, Run setup again | FieldHelp | Nothing is deleted. Your current choices are filled in. | R3 |

**Primary action rule** (action bar): the primary is "Open {tool}" when the next thing happens in the window of a tool wayPoint started. There is no primary when the next thing happens inside the sim (push back, load the aircraft, unpause): the bar names the thing. "Recheck now" is never primary. While a sheet or dialog is open, the action bar is inert and its primary is not drawn as primary.

**Considered and left out:** tooltip on labelled buttons; help on the appearance setting; help on stale rows (pill, age and Fetch latest say it); help on step modes (renamed instead); help on stage names (the stage pictograms and the Flight record carry them); a "what is a flow" popover (the step list shows it).

## 13. Differences in words

A difference is said, never signed. No plus, no minus, no dash.

| Case | Pattern | Example |
|---|---|---|
| Amount under or over the plan | {amount} under the plan · {amount} over the plan | 6,300 kg under the plan · 170 kg over the plan |
| Time | {duration} later than planned · {duration} earlier than planned | 2 min later than planned |
| Equal, numbers | No difference | No difference |
| Equal, words or codes | Same | Same |
| Codes that differ | {n} characters differ from the {reference} | 2 characters differ from the booking |
| Nothing to compare yet | Say why, or leave the cell empty | Not checked yet |
| Button | Accept {amount} {under or over} | Accept 6,300 kg under |

The amount is mono (`wp-diff__amount`), the words sans. The row's status gives the colour; the words give the direction. In a table the column is "Difference"; the cell needs no basis line because the words already name the reference.

## 14. Airports and routes

An airport that stands alone as a label shows its code with its real name under it (`wp-airport`). The names, exactly:

| Code | Name | City (city card) |
|---|---|---|
| LBSF | Vasil Levski, Sofia | Sofia |
| EDDF | Frankfurt am Main | Frankfurt |
| EDDK | Cologne Bonn | Cologne |
| LGAV | Eleftherios Venizelos, Athens | Athens |
| LOWW | Vienna Schwechat | Vienna |

- A route is two airports with the aircraft between them (`wp-route`); in the flight header it is `--lg`. Screen readers hear "LBSF Vasil Levski, Sofia to EDDF Frankfurt am Main".
- In running text and in dense values: "LBSF to EDDF". Never "LBSF-EDDF", never a dash or an arrow.
- Inside a sentence the code alone is fine: "Runway 25L at EDDF".
- After a diversion: the new destination in the route, then "planned EDDF" with the planned code struck.

## 15. Profile strip and Flight record

The profile strip replaces the stage line on every Flight screen (round 5). It sits under the header, across the main column.

- Caps: the ICAO code with the real name under it ("LBSF", "Vasil Levski"; "EDDF", "Frankfurt am Main"). The departure cap carries off blocks, the arrival cap on blocks.
- Six markers, always with these names: Off blocks · Take-off · Top of climb · Top of descent · Landing · On blocks. First line: the name and the Zulu time. Second line, in words: planned "plan"; happened "2 min late", "3 min early", "on time"; still ahead "in 1 h 05 min", or "estimate, 1 min late" once the estimate differs from the plan.
- Stage names under their part of the line, with the stage pictogram: Taxi out · Climb · Cruise · Descent · Approach · Taxi in. Narrow parts show the pictogram alone until they are current. Prepare and On stand are the caps.
- Beside the aircraft: "Next {KEROP}, {42 nm}, {6 min}". On the ground "Next runway {27}"; on approach "Next runway {25L}, {3.0 nm}".
- Half hours on the ground line: "20:30Z", "21:00Z".
- Before the plan: "The profile draws here when wayPoint picks up the plan". No plan: "No plan: the line draws itself as you fly"; the arrival cap reads "Arrival shown after landing".
- Go-around: "Go-around {21:58Z}" beside the bump. Diversion: "Diverted {22:03Z}", the planned destination as "{EDDF} planned" with the code struck through, the new cap with its own code and name.
- Gap: "Not recorded {20:47Z} to {20:49Z}"; still open: "Not recorded since {20:47Z}". Sim silent: "Last seen {20:46Z}".
- A point read on the chart: "{20:44Z} · {FL360} · {5,600 kg} plan". Fuel on the strip is always the plan's.
- The button reads "Flight record". It opens the vertical list (`wp-stage-rail`) in a sheet titled "Flight record", sub-line "{callsign} · {route in words}". There a repeat is "Approach · 2nd" and a loop is an indented dashed entry. Nothing is rewritten.
- Launcher sub-steps ("Start your tools · 7 of 8") stay in the Prepare screen, not on the strip.

## 16. City cards

- Kind word with its icon: Departure (takeoff), Arrival (landing), Alternate (alternate).
- The city in its English name: Sofia, Frankfurt, Cologne, Athens. Then the airport (§14), then local time with "local", then Z under it: "21:31 local" over "19:31Z".
- At most one secondary action, a verb. For charts it is "Open Navigraph Charts": it opens the app, never a particular chart (wayPoint cannot pick one), so nothing may promise "the right chart".
- The skyline is decoration only (`aria-hidden`), never a label and never a logo. A city without its own skyline uses the airfield.
- Default (stacked: the words, then the skyline as a full-width band) on Home and New flight; compact (one row, skyline on the right) on Prepare, arrival cards and the wizard; slim (with compact) when the card shares its row.

## 17. Benefit lines

A tool that isn't connected says what connecting gives you, in one line under its state (`wp-benefit`, sparkle icon). Use these strings exactly:

| Tool | Benefit line |
|---|---|
| SimBrief | Your plan's fuel, weights, route and times, checked against the aircraft. |
| VATSIM ID | Shows when you're online and warns you before the unattended limit. |
| vAMSYS | Your bookings appear here, so an older open booking can't surprise you. |
| vAMSYS Pegasus | Started for you once you're on VATSIM, in the right order. |
| vPilot | Started for you. wayPoint sees the moment you connect. |
| GSX | Ground services seen from here: boarding, fuel truck, pushback. |
| Any2GSX | Boarding and fuelling progress, checked against your plan. |
| Active Sky | Started for you with the sim, so the weather is ready at the gate. |
| Navigraph Charts | Opens tonight's route in Navigraph Charts, in your browser. |
| adsb.lol | A free source, which only knows the route. |
| Forecast | The forecast and the warnings, from aviationweather.gov. |
| Fenix A320 | Your aircraft's state followed through the sim, from parking brake to engines. |
| MSFS | Position, stage and landing recorded for every flight. |

Never a benefit line on a connected tool, and never more than one per tool.

## 18. Icons

- Every tool has one tinted tile (`wp-icon-tile`, `data-tint`) used everywhere it appears. An app with a drawing in `app-icons/` shows that outline drawing instead, without a tile (owner statement 53). The tint is identity, never status: MSFS slate · Fenix A320 azure · Navigraph Charts azure · GSX sand · Any2GSX copper · vPilot indigo · vAMSYS Pegasus rose · vAMSYS plum · Active Sky cyan · SimBrief olive · VATSIM data teal. wayPoint's own things (recorder, flows) use the untinted tile.
- Status keeps its own word beside the name, with an icon only where the icon says more (section 7) ("Running · since 19:14Z").
- Now card titles, instrument tiles, comparison checks and card titles start with an icon (`wp-icon-label`). The icon repeats the word; it never replaces it.
- Instrument tiles use the same icon for the same value on every screen: Off blocks `off-blocks` (a wheel and chock), Vertical speed `vertical-speed`, Last position `map-pin`. A recorder that was interrupted uses `paused`.
- Stage pictograms are only for stages, and never a real vendor logo. Only outline drawings based on logos are stored in this repository, never a vendor's own picture.

## 19. Interaction states

- Everything you can press has hover, pressed and focus; selected and disabled where they apply.
- Nothing depends on hover. On the tablet, pressed and selected carry it.
- Cards that open something lift slightly on hover (transform only, 150 ms or less) and press flat. No looping motion.
- Selected is obvious: accent edge, accent wash, and the control's own mark or word.
- The nav rail's current item has an accent edge as well as its wash.

## 20. Words that replaced round 2

| Was | Now |
|---|---|
| A route written with an en dash between the codes | Route component; "LBSF to EDDF" in text |
| A time range written with an en dash | "20:47Z to 20:55Z" |
| A signed amount with a minus sign and an "aircraft minus plan" basis line | "6,300 kg under the plan" |
| "Accept" with a signed amount | "Accept 6,300 kg under" |
| A lone dash in an empty cell | "None", or an empty cell |
| Stage rail and stage summary row | Profile strip (round 5; it replaced the stage line); the rail only in the Flight record sheet |
| "Connect {tool} to check {item}." alone | The same note plus the tool's benefit line |
| "Next for you: {thing}" in the bar | An ask (another tool's window) or a quiet line (the sim, or wayPoint's own choice) |
| "9 of 9 running · vAMSYS not connected" | "9 running"; the vAMSYS sign-in is an optional quiet line in the full list |
| Home | Start: "How are you flying tonight?" |

## 21. The tool strip and Start (round 4)

Every ask string lives in section 23, and only there. This section keeps the tool strip and the Start screen.

| Key | Where | Component | Text | Note |
|---|---|---|---|---|
| strip.forward | Strip, a tool steps forward | Name + line | {vPilot} · Not on VATSIM since {21:00Z} · {MSFS 2024} · No data for {6 min} · {Fenix A320} · Not loaded since {20:47Z} | R4 |
| strip.label | Strip, accessible name | Button name | Tools: {9 running}. Open the full list. | R4 |
| start.title | Start, page title | Title | What are you flying tonight? | R10; was "How are you flying tonight?" |
| start.sub | Start, under the title | Text | Pick a scenario and type where you are going. wayPoint works the tools behind it. | R10: the pilot picks a scenario, never a flow |
| start.from | Featured card, From field | Field + city card | From · {LBSF} prefilled · Where {XA-DNA} parked · change it if you like | R4 |
| start.does.simbrief | SimBrief scenarios | Quiet line | Start opens SimBrief's planning page with {LBSF} to {EDDF} and the {A320} filled in. The rest starts once the plan is made. | R4 |
| start.to.icao | Every scenario | Field | To · Four letters, for example EDDF · Where to tonight? Type the airport's ICAO code. · wayPoint doesn't know that code. Check the four letters, for example EDDF for Frankfurt. | R4 |
| start.to.optional | Free flight | Field | To · Optional · four letters · Optional for Free flight: wayPoint records where you land either way. | R4 |
| start.ready | Card | Quiet line | Ready | R4 |
| start.resume | Interrupted flight | Now card | Continue {DNV418}, {LBSF to EDDF} · Resume or end | R4 |
| start.other | Under the resume card | Section title | Or start another flight | R4 |
| start.new | Last card | Card | Your own flow · Copy a scenario's flow and change the tools behind it. · Make one | R10 |

## 22. The flight screen (round 5)

A value in the Now band is a label, the value, at most one more line, and one comparison against the plan in words. Source and age are not printed under it; they are in "How measured", one tap away. Say the limit once, in plain words, never as an apology.

| Key | Where | Component | Text | Note |
|---|---|---|---|---|
| vital.plan.same | Now band, comparison | Text | The planned level here. · As planned. · Same runway as the plan. | R5 |
| vital.plan.diff | Now band, comparison | Text | {500 ft} under the plan here ({FL230}). · {4 kt} more than the plan here. · Landing about {22:02Z}, {1 min} after the plan. · Plan {12 min}. | R5, differences in words (§13) |
| vital.flag.plan | Value that can't be read, plan stands in | Flag | plan | R5. Never a live figure, never "Matches" |
| vital.plan.unreadable | Under a plan-tagged value | Text | The plan at this point. The {Fenix}'s fuel can't be read. | R5 |
| vital.flag.stale | Stale value | Flag, clock | Stale, {6 min} | R5 |
| vital.flag.unknown | Unknown value | Value | What is missing: Not known · Not recorded · VATSIM not read (row "Unknown" above) | R5, with the reason under it |
| measure.kicker | Popover | Kicker | How measured | R5 |
| measure.rows | Popover | Terms | Source · Age · Method | R5 |
| measure.source.derived | Popover, derived on the plan route | Text | Computed by wayPoint on the plan route | R5 |
| measure.age | Popover | Text | {just now} · Position {just now}; plan read {19:13Z} · Stale: last read {20:46Z}, {6 min} ago | R5 |
| measure.limit.aircraft | Popover foot | Text | The aircraft's own computer can't be read, so its {top of descent} may differ. | R5 |
| measure.limit.plan | Popover foot | Text | wayPoint never shows a plan value as measured. | R5 |
| descent.rule | Descent, lead comparison | Text | About {1,900 ft} high by the 3 to 1 rule ({22,700 ft} at {68 nm}). A rule of thumb. | R5 |
| runway.wind | Runway vital | Text | Headwind {12 kt}, {7 kt} across from the left | R5. "Tailwind", "from the right" likewise |
| runway.atis | Runway vital, arrival card | Text | ATIS {J}. The plan's runway. · ATIS {H} · landing {25L and 25R} · {25L} is the plan's runway. | R5. Runways as the ATIS gives them; the plan's is named as the plan's |
| gates | Approach | Lights | 1,000 ft, passed · 500 ft | R5, never an alarm |
| goaround.count | Go-around | Text | A good decision. Only the final approach is scored. | R5 |
| landing.rate | Taxi in, lead | Value + text | {182} ft/min · Runway {25L}, {22:04Z} · In the aiming zone, close to the centreline. | R5 |
| landing.point | Taxi in | Value + text | {410} m · past the threshold, about · {2} m · right of it, about | R5, "about": scenery can differ |
| ahead.title | Aside | Title | Ahead · Ahead, as of {20:46Z} · Before you leave | R5 |
| ahead.note | Ahead item | Text | On the plan route · Step climb to {FL380} in the plan · First waypoint | R5 |
| bar.quiet.taxiout | Action bar, Taxi out | Quiet line | No ask is open. From the take-off roll to 3,000 ft wayPoint raises nothing. | R5 |
| bar.quiet.descent | Action bar, Descent | Quiet line | No ask is open. Below 3,000 ft wayPoint raises nothing until you have left the runway. | R5 |
| bar.quiet.approach | Action bar, Approach | Quiet line | wayPoint is quiet until you have left the runway. | R5 |
| bar.quiet.taxiin | Action bar, Taxi in | Quiet line | Runway vacated. {2} asks wait until you are on stand. | R5 |
| bar.more | Action bar, in flight | Menu | More · Waypoint list · Flight record · Away mode… · Divert… | R5 |
| stand.disconnect | On stand | InlineNote | On stand, wayPoint takes {DNV418} off VATSIM through vPilot's plugin. | R5, reworded for statement 58 (round 14) |
| strip.quiet | Tool strip, all running | Word | Tools | R5. Hidden text: "Tools: all running", "Tools: {6 of 9} running" |
| sheet.tools.meta | Tools sheet | Meta | All running · {2} stale since {20:46Z} | R5. Rows: one state word (Running, Loaded, Connected, Plan read, Read, Recording, Stale) |
| silent.banner | Banner, sim silent | Neutral | **MSFS isn't sending data** · since {20:46Z}. Values read from the sim stopped at that moment; plan values stay. | R5 |
| next.off.tone | Open leg, the next gate at the stand | Countdown in a tone | in {24} min · in {12} min · in {3} min · {3} min late, the time with "plan" under it | 1.0.12. The words carry the tone: calm more than 15 min before, near from 15, now from 5, late from 1 min after. The colour is gentle and only adds to them. Off blocks only; nothing blinks, sounds or notifies |
| weather.rows | Weather box, beside the picture | Rows | Wind from the {south-west}, {220°}, {12} kt, gusts {22}, swinging between {180°} and {240°} · {6 km} in {light rain}. Lowest {4,000 m} to the {north-east}. Runway {27}: {600} m along the runway, {rising} · Recent {rain} · {Broken cloud} at {1,800} ft, {overcast} at {4,000} · {12} °C, dew point {9} °C · QNH {1009} ({29.80} inHg) · Transition level {70} | 1.0.11. The report whole, also what the open leg shows; only the runway and the approach are left out there. No weather that matters, No clouds that matter: only where the report says so |
| weather.more | Weather box, under the picture | Rows | Wind shear reported: runway {27} · all runways · Next two hours: at times {3,000 m in rain showers} · becoming {…} · {30}% chance of {…} · no change that matters · {Automatic} report. Remarks: in the {METAR} | 1.0.11. "Next two hours" only for a METAR's trend without times; else "Expected: …, until {11:30Z}". "Corrected" and "Special" likewise. Remarks differ by country and are not put into words |
| weather.own | Weather box, a part wayPoint can't read | Rows | Not measured: {dew point}, {VV///} · the report's own words, up to eight parts, then "and more in the {METAR}" | 1.0.11. Never a guess, never a part left out in silence. Outside text, drawn as text |
| weather.press | Weather box | Press | METAR · ATIS | 1.0.11. Named after the text it opens. The sim's own values have no text and no press |
| sector.title | Weather box in climb and cruise, title | Title, right side | On this sector · Until top of climb · Until top of descent · Until landing | 1.0.12. The sector is the part of the route being flown, up to the next gate; not an ATC sector |
| sector.here | The same box, first rows | Rows | Wind here {262°} {41} kt · Outside air here {-29} °C · MSFS, {just now} · MSFS, {4 min ago} · Stale, {6 min} · Not known | 1.0.12. Outside air stands here and no longer under Also. An old reading carries its age in the flag |
| sector.plan | The same box, next rows | Rows, tagged "plan" | Wind at {MIRVO} {268°} {46} kt · Wind at top of climb · Wind at top of descent · Calm · Wind at {XEXB} Not on the plan | 1.0.12. The next three waypoints that have a wind on the plan, then the gate, which keeps its row without one |
| sector.more | The same box, under the rows | Quiet line | {4} more waypoints before top of climb / top of descent / landing · 1 more waypoint before {…} · {3} waypoints before {landing}, no wind on the plan | 1.0.12. Only when some are left out. The last when no waypoint before the gate has a wind |
| sector.warned | The same box, under the rows | Lines, the kind in amber | Severe turbulence near {ARLIS}, up to {FL380}, until {22:00}Z · Thunderstorms here near {ARLIS}, level not told, from {21:00}Z until {22:00}Z · {…} in {120} nm, {…} | 1.0.12. Every warning on the way to the next gate; gone once its time is over |
| sector.none | The same box, in the place of a warning | Line | No storm or turbulence warnings on this stretch · Warnings not read in full · Warnings not read · Can't tell the warnings: those read are over · Can't tell the warnings now | 1.0.12. "No" only when every warning was read and none was on this stretch. "Over" when there were some on it. The last while wayPoint isn't answering |
| sector.unplaced | The same box, in the place of the plan's rows | Line | wayPoint can't place you on the plan route · No plan, so only what the sim reads | 1.0.12. Then only the sim's rows stand |
| sector.foot | The same box | Foot | Real-world warnings, read {19:12}Z | 1.0.12. They are read when the plan comes in and at top of descent, never for this box |
| next.off.none | Open leg, off blocks without a time | Dash and line | No off-block time on the plan | 1.0.12. A plain dash where the countdown stands, hidden from screen readers; no colour. A page that lost the core keeps the plan time without countdown or colour |
| leg.flaps | Open leg, Taxi out, Climb until up, Descent, Approach, Taxi in | Value | Up · {1+F} · Position {2} of {5} · Position {2} | 1.0.12. The lever, not the flaps. The name from wayPoint's own table of types; a type without a row gets the number, never a guessed name. Without the count of positions the number stands alone. How measured: MSFS · The position of the flap lever, read from the sim. Not the flaps themselves. |
| leg.flaps.unknown | The same | Unknown | Not known · The aircraft doesn't report it. | 1.0.12. In the climb it stands too: wayPoint can't tell that the lever is up |
| leg.autopilot | Open leg, Climb, Cruise, Descent, Approach | Value | On · Off | 1.0.12. "Off" only once the aircraft reported it on in this flight. How measured: MSFS · The sim's autopilot switch. Off is said only once it was on in this flight. |
| leg.autopilot.unseen | The same | Unknown | Not known · Not seen on yet, so wayPoint can't tell. | 1.0.12. The sim gives 0 and it was not on in this flight. Never "Off" here. How measured: MSFS, with the reading's age · The sim's autopilot switch reads 0. That can mean off, or that this aircraft doesn't report it. |
| leg.autopilot.unknown | The same | Unknown | Not known · This aircraft doesn't report its autopilot. | 1.0.12. Only when no reading comes at all. Never "Off" here |
| leg.mach | Speed tape, under the airspeed; Climb, Cruise, Descent | Figure | M .{78} · M {1.02} | 1.0.12. From FL250 up (placeholder). Not read: the airspeed alone, no word for it. The picture's label says "Mach 0.78" |
| leg.loading.count | Open leg at the stand, one line a service: Fuel, Cargo, Passengers, always in this order | Count over its bar | {4,850} of {8,400} kg [plan] · {35} % · {64} of {162} [plan] | 1.0.12. The part after "of" is the plan's and carries the "plan" tag. Fuel in whole 10 kg, rounded down, only once the aircraft's fuel rose while GSX refuels; more than planned is shown as it is. Without a plan the number stands alone. A digit that changed flips once; with less motion the number just changes |
| leg.loading.word | The same, no count | Word and moving bar | Refuelling · Loading · Boarding | 1.0.12. GSX is at it and gives no number. Never a guessed one, no time left. Once the reading is old the track is empty |
| leg.loading.state | The same, not at work | Word | Not yet · Called · Skipped · Not available · Not known | 1.0.12. Done is the full bar and the check, no word. Cargo has no state of its own in GSX: it goes with the boarding, and is Not known when no percent was read by the end. No bar moves here |
| leg.loading.label | The picture's label, for a screen reader | One sentence a service | Fuel: {4,850} of the {8,400} kg on the plan. · Cargo: {35} %. · Passengers: {64} of the {162} on the plan. · Fuel: Done. | 1.0.12. Never each flip. Paused, stopped or the core lost: the picture is faint and still, and the label ends "The numbers are the last ones read." |

## 23. Prepare, who does each step, the asks in time order, and Connections (rounds 6 and 11)

Source: product-spec 4.1 rows 3 to 15, 5.1, 5.2, 6.1, 6.2, 6.4. Every ask string lives here and nowhere else: the rows that used to sit in section 21 were removed in round 7, and the ones still in force were moved in. Since round 11 (spec 4.6, owner statement 34) the default is that wayPoint does the step itself and reports it; the pilot is asked only where the tool gives no way, and the ask says so in one quiet line. Three kinds, in these words: **wayPoint does it** (starts the tools, files on VATSIM, loads the aircraft, connects and disconnects through vPilot's plugin, starts and completes the flight in Pegasus with its own buttons; books as section 26 says; owner statement 58), **One press** (the page is filled in and the pilot presses the tool's own button once: Generate), **Asks you** (Import the plan, Check your report). Never claim wayPoint presses Generate, imports into the Fenix or files the report other than through Pegasus's own buttons. Where wayPoint's own way can fail (loading the aircraft, connecting, starting the flight in Pegasus), the screen shows the main path and one fallback in which the old ask returns, said plainly and without blame. An ask uses the other tool's own button names (Book Flight, Send to VATSIM, Submit, Generate, INIT REQUEST, Connect).

| Key | Where | Component | Text | Note |
|---|---|---|---|---|
| start.vamsys.does | Start, vAMSYS cards, the airline has not enabled booking inside wayPoint | Quiet line | Start opens your airline's booking page. Book {LBSF} to {EDDF} there; wayPoint checks the plan against it. | Spec 4.1 row 2 and 4.5 mode 2. Mode 1 is start.vamsys.books in section 26 |
| start.finish-setup | Start, a scenario whose setup was skipped | One quiet line and a link | Finish setup for this scenario · Connections | Round 6, owner: identifiers are asked only at first run and changed only on Connections. No field on any card; "Needs your VATSIM ID" with a field (round 4, start.missing) is gone |
| start.callsign | Start, SimBrief scenario cards | Field and hint | Callsign · Optional. Filled into SimBrief and handed over for vPilot. Remembered. | Assumed, Q10 |
| ask.1.book | At Dispatch, vAMSYS, the switch off | Ask, seen | **Book your flight in vAMSYS** · vAMSYS is open in wayPoint's window. Pick your flight, set network VATSIM and SimBrief on, then press Create Booking there. wayPoint reads the plan after that. · Open vAMSYS · I've booked it | The pilot books; wayPoint only looks at the open page. Never promise a page for the route |
| ask.1.notyet | The press found no new plan | The same ask | **The new plan isn't there yet** · SimBrief's latest was made {08:12Z}, before you pressed Dispatch. Press I've booked it again in a moment. · Use this plan · I've booked it | An older plan is taken only by its name, through Use this plan |
| plan.look | Fly, SimBrief | Card | **Plan already made?** · wayPoint looks only when you press. · Check SimBrief for a plan | One press is one read. Never worded as if wayPoint watches SimBrief |
| ask.1s.plan | At Dispatch, SimBrief scenarios | Ask, seen | **Making your plan** · wayPoint fills in SimBrief's form, checks it and presses Generate Flight once. Nothing to press. · with the switch off: SimBrief is open in wayPoint's window, filled in. Press Generate Flight there; wayPoint reads the plan after that. · Open SimBrief · I've generated it | Alternate not prefilled: no source before the plan |
| bar.filing | With the plan, vAMSYS online | Quiet line | wayPoint is filing {DNV418} on VATSIM. It shows in VATSIM's data about 2 min after. | Statement 58: no ask. Was "Submit the filing" |
| bar.filing.simbrief | Plan picked up, SimBrief and VATSIM | Quiet line | The same line as bar.filing | Statement 58: no ask |
| load.doing | Sim ready | Quiet line and card, no ask | wayPoint is loading {XA-DNA} at {LBSF} in MSFS 2024. Nothing for you to do yet. · **Loading {XA-DNA} at {LBSF}** · Handed to the sim · Check: aircraft at {LBSF} · Waiting | wayPoint does it (spec 4.6). Ahead says: Aircraft at {LBSF} · wayPoint is loading it |
| toast.loaded | The sim has the flight | Toast, wayPoint mark | **{XA-DNA} is at {LBSF}** · wayPoint loaded the Fenix A320 at a stand. MSFS 2024 has it where the plan starts. | The card then reads At {LBSF} · Matches |
| ask.3.load | Fallback only: the sim did not take the flight | Ask, seen | **Load the Fenix at {LBSF}** · MSFS 2024 did not take the flight from wayPoint. In the World Map pick {LBSF}, a gate and the Fenix, then Fly. · Open MSFS 2024 | Card: The sim did not take the flight from wayPoint. This one is yours, this time. · Not loaded. No blame, no red |
| bar.pegasus | Pegasus running, aircraft at the gate | Quiet line | wayPoint is starting {DNV418} in Pegasus. Signing in there signs out your other PCs. | Statement 58: wayPoint presses Pegasus's own buttons; no ask |
| ask.4.escalated | Fallback: Pegasus did not answer; parking brake released, not Done | Ask, warning | **Start the flight in Pegasus** · Parking brake released. wayPoint needs you: start the flight in Pegasus now, or tap Done if it already tracks. · When wayPoint pressed or may have pressed it: Look in Pegasus first. | Fallback only. The only ask that turns amber |
| ask.5.import | Plan current, aircraft loaded | Ask, seen | **Import the plan in the Fenix** · Plan is current. Import it in the Fenix EFB, then INIT REQUEST. · wayPoint can't do this for you: the Fenix has no way in for it. | A gap (spec 4.6). Done instead of seen without Any2GSX |
| ask.5.wait | SimBrief's latest plan is not tonight's | Ask, no way in | **Wait before importing** · SimBrief's latest plan goes to {LGAV}. The Fenix would import that one. · Check again | |
| bar.connect | After the briefing: filing seen, loading done | Quiet line | After the briefing, wayPoint connects {DNV418} ({A320}) to VATSIM through vPilot's plugin. | Statement 58: no ask and no primary. Connect vPilot can be switched off in Flows |
| ask.6.fallback | wayPoint could not connect | Ask, seen | **Connect to VATSIM in vPilot** · wayPoint could not connect for you. Paste both in vPilot, then press Connect. · Callsign {DNV418} · Type {A320} (Copy) · Open vPilot | The old ask, as the fallback only |
| bar.disconnect | Debrief bar | Quiet line | wayPoint is taking {DNV418} off VATSIM through vPilot's plugin. | Statement 58: no Disconnect button. Done stays the one primary |
| ask.R | A program didn't start | Quiet line, own buttons | {vPilot} didn't start. The run is paused; {Pegasus} waits. · Skip step · Retry | The only red |
| ask.vpilot.away | Away limit near | Ask, seen | **Disconnect in vPilot, or tell wayPoint you're back** · {25 min} without input on VATSIM. Disconnect before {21:03Z}. · I'm back · Open vPilot | Moved from section 21 |
| ask.report | On stand, engines off | Ask, done | **Check your report on the airline site** · Pegasus sends the report at shutdown. wayPoint opens the page for you. · wayPoint can't see this · Open report page · Done | The one report ask (rounds 4 and 5 merged). Its result line is debrief.bar in section 24 |
| ask.close.seen | Ask, wayPoint sees the result | Hint, eye | wayPoint will see it | Moved from section 21 |
| ask.close.done | Ask, wayPoint cannot see it | Hint, struck eye | wayPoint can't see this | Moved from section 21 |
| ask.skip | Every ask | Button, outlined | Skip filing · Skip booking · Skip the plan · Not this time on the others | It says what is left out. Every button of an ask is the same size |
| ask.do | An ask that needs the pilot | The one filled button, last | Sign in to {VATSIM} · Do the security check · Look at the form · Look at {vAMSYS} · Choose the airline · Choose the flight · Choose the aircraft · Open {SimBrief} again · Book it for me · Fill in SimBrief · File it myself | The thing to do now, named by what it does, never "window" or "site". The line says what happened and names it |
| ask.works | wayPoint works | Line, no filled button | wayPoint is filing your plan on VATSIM. Nothing to press. | Only the skip is left |
| ask.later | Bar end | Button | {2} more later | Moved from section 21 |
| record.ask.seen | Flight record sub entry | Text | Ask · {Import the plan in the Fenix} · Seen by wayPoint {19:23Z} | An ask the pilot closed |
| record.waypoint | Flight record sub entry, wayPoint mark | Text | wayPoint · {Loaded XA-DNA at LBSF} · Done by wayPoint {19:19Z}: MSFS 2024 has the Fenix A320 at {LBSF} · wayPoint · Connected to VATSIM as {DNV418} · Done by wayPoint {19:38Z}, through vPilot's plugin · wayPoint · Filed on VATSIM · Done by wayPoint {19:13Z}, from the booking; on the network as {DNV418} {19:15Z} · wayPoint · Started the flight in Pegasus · Done by wayPoint {19:20Z} | A step wayPoint did itself: never written as an ask |
| toast.plan | Ask 1 closes | Toast | **Plan picked up: {DNV418}, {LBSF} to {EDDF}** · wayPoint read your SimBrief plan, made {19:12Z} with the airline's tag. It matches what you typed. | A closing toast says what wayPoint saw |
| toast.filed | Ask 2 closes | Toast | **Filed on VATSIM as {DNV418}, {19:13Z}** · Same airports, alternate, level, aircraft and route as the plan. | |
| toast.connected | wayPoint connected after the briefing | Toast, wayPoint mark | **Connected as {DNV418}** · wayPoint connected through vPilot at {19:38Z}, with {A320} from the plan. The network shows the callsign you filed, with the plan attached. | |
| differ.airports | Plan's airports differ from Start | Differ card, two choices | **Plan goes to {EDDK}. You typed {EDDF}.** · Use the plan's airport · Open booking page | Both values with source; wayPoint picks neither |
| differ.filing | Filing differs from the plan | Differ card | **Filed {FL340}. The plan says {FL360}.** · Open airline site · Check again | |
| differ.position | Aircraft at another airport | Differ card | **Your aircraft is at {LOWW}. The plan starts at {LBSF}.** | |
| prepare.lead | Now band, Prepare | Vital | Off blocks in {27} min · Plan {19:40Z} | Before the plan: Plan · None yet · Nothing is read until you press. |
| prepare.checks | Now band, Prepare | Vital | {3} of 4 match · Left: your callsign, once connected. | Check rows: Plan is tonight's · Filed plan · Aircraft at {LBSF} · Callsign on VATSIM; states Matches, Waiting, Doesn't match |
| prepare.loading | Now band and loading card | Vital, progress | Boarding {96} of {162} · Refuelling in GSX · Refuel done in GSX | Grey while it runs, never amber. No fuel figure and no match on the Fenix; the plan's block fuel is tagged plan |
| prepare.run | Under the Now band, while programs start or the run stands still | Run row | Starting your apps · In flow order. wayPoint never starts GSX or Any2GSX. | States: Waiting, After MSFS is ready, After Active Sky, Starting..., Running, Was already running, With the sim, Didn't start, Not started, Not running, Not known |
| prepare.run.held | The run, before everything is confirmed | Line | Starts after {the booking, the plan and the filing}. Waiting for {the plan}. | Names only the steps this scenario has |
| prepare.run.skipped | The run, a step was skipped | Line, button | You skipped {the plan}. Your apps have not started. · Start the apps anyway | Skipping is not a confirmation |
| prepare.run.sim | The run, MSFS started | Line | Waiting for MSFS, then {REX Atmos Core}. | The chain's Start says the same |
| prepare.run.notReady | The run, 15 min without MSFS | Line | MSFS was not ready in time. {REX Atmos Core} has not started. | The button is in the ask: ask.startRest |
| prepare.run.closed | The run, MSFS closed while apps wait | Line | MSFS closed. {REX Atmos Core} has not started. | Never mixed up with not ready |
| ask.startRest | Programs are missing and nothing is starting | Ask | Start the rest · Still to start: {MSFS 2024, vPilot and Pegasus}. {wayPoint closed before it was done.} · Start the rest | Other ways: Start {vPilot} myself · They run already · Not this time |
| ask.startRest.none | wayPoint can start none of it | Ask | Start {vPilot} · It asks for administrator rights, which wayPoint never gives. Start it yourself. · It runs already | No Start the rest. For MSFS it adds: {vPilot and Pegasus} start by themselves once MSFS is ready. |
| cancel.starting | Cancel this flight? | Limit line | Starting stops: no app that still waits is started. What already runs is left alone. | |
| briefing.title | Before connecting | Briefing card | Briefing before you connect · Runway in use {27} · ATIS {C} · Online at {LBSF} · Squawk: Shows once a controller assigns it | |
| briefing.noatis | No ATIS online | Briefing card | Planned runway {27} · No ATIS online at {LBSF}, so the runway in use is not known. · Nobody is online at {LBSF}. | Never a runway guessed from the wind |
| ready.line | All checks match, loading done | Quiet line | Push back when cleared. wayPoint follows from the aircraft. | Spec 4.1 row 15 |
| queue.title | Ask queue | Title and note | Asks and steps in this flight · {wayPoint mark} marks a step wayPoint does itself, with the time once it is done. Asks come one at a time, in the bar. Press a later one to bring it forward. Not this time skips one; the Flight record keeps it. | Asks: Seen {19:13Z} · Done {19:20Z} · Booked {19:07Z} · Now · wayPoint will see it · You tap Done · Not this time {19:20Z}. wayPoint's own steps: wayPoint does it · wayPoint is on it · wayPoint connects · wayPoint did it {19:19Z} |
| record.unconfirmed | Flight record | Dashed row | wayPoint · Start the flight in Pegasus, not confirmed · Pegasus did not answer at {19:20Z} · wayPoint can't tell whether it follows this flight | |
| tools.states | Tools sheet | One state word | Running · Starting... · Waiting · Loaded · Connected · Plan read · Read · Didn't start · Stale | Flow order; no times, sources or counts in the list |
| conn.title | Connections | Page head | Connections · Every tool you own, what it adds, and which scenarios use it. Sign-ins happen on the provider's own page; wayPoint never asks for a password. | |
| conn.groups | Connections | Group heads | Nothing to grant · Type an identifier · Sign in | |
| conn.states | Connections | State word | Found · Open · Saved | Change opens the row's field in place |
| conn.vamsys.signin | Connections only | Row with a state | See section 26 (conn.vamsys.*). Replaced in round 10: was the one line "Optional. Available when your airline enables it." | Never a count, "missing" or "not connected"; never an error; never on the flight screen, the checks or the tool strip |
| conn.signin.labels | Connections, a service the pilot signs in to | Label | SimBrief sign-in · vAMSYS sign-in · VATSIM sign-in | 1.0.13. The state beside it is one of the status words |
| conn.links | Connections, what leads elsewhere | Label, words | Tracker · Pegasus · Client · vPilot · Started and closed by wayPoint · see Flows | 1.0.13. The last only for a program wayPoint both starts and closes: never GSX or Any2GSX |

## 24. The debrief, Insights and states (round 7)

Source: product-spec 8 and 9, work-order items C8, E1 to E6, G1. The voice is spec 8.3: encouraging, specific, one thing to try, compared only with the pilot's own history, never scolding. Nothing compares the pilot with anyone else. A score is never shown without its parts. Every number opens "How measured" on demand; nothing is printed under it. {Braces} mark values.

**Words to use.** Firm, not hard. Not yet stable, not unstable. In the healthy band, not good or bad. A good decision, for a go-around. One thing to try, not a mistake. Your own time, never slow. What is missing and why, never a guess.

| Key | Where | Component | Text | Note |
|---|---|---|---|---|
| debrief.title | Debrief head | Title and sub | Debrief · {DNV418} · {Monday 14 December} · {Fenix A320 XA-DNA} · on VATSIM · {806} nm · block time {2 h 31 min}, {6 min} more than the plan | Spec 8.2 |
| debrief.times | Times strip | Stops and legs | Off blocks · Take-off · Landing · On blocks · plan {19:40Z} · {2 min} late · Taxi out, plan {12 min} · In the air, as planned · Taxi in, plan {4 min} | Planned above actual; the difference in words: late, early, as planned |
| score.label | Score total | Label, number, basis | wayPoint score · landing · {83} of 100 · from all 5 parts · from {2} of {4} parts | Never "points" beside the airline's points. The basis line is always there |
| score.landing.parts | Landing score | Part names | Stable at 1,000 ft and 500 ft · Landing rate in the healthy band · Pitch, bank and G · Touchdown in the aiming zone · Centreline | Spec 8.5, draft weights 35, 25, 15, 15, 10 |
| score.flight.parts | Flight score | Part names | Flew the plan · Air time against the plan · On time · Fuel burn against the plan | Draft weights 40, 30, 15, 15 |
| score.sub | Under a score title | Text | The parts first, then the number. The softest landing is not the best one. · Scored on its own. The landing is not counted again here. · Only the final approach is scored. A go-around never lowers a score. | |
| score.leftout | A part that can't be measured | State and reason | Left out · Online under ATC, holds, slots and vectors are not yours. · wayPoint can't read fuel on the {Fenix A320} yet. | Dashed, neutral. Never a zero |
| score.partsonly | First three flights on a type | In place of the number | Parts only for now · A score starts with your fourth flight on a type. This is your {first} on the {Fenix A320}. | Spec 8.5 |
| score.band.wide | Landing rate part, crosswind or gusts | Reason line | {410} ft/min. The band was widened to {100 to 450} ft/min for the crosswind and gusts. | The widening is always said |
| score.how | Score head | Ghost button | How scored | Opens the method and its version (draft method, version 0.1) |
| coach.kicker | Coaching note | Kicker | Went well · One thing to try | At most two notes in a debrief |
| coach.good | Note, went well | Line and history | Smooth and on the centreline: {2 m} right of it at {182} ft/min. A tidy arrival into {EDDF}. · That is {9} landings in a row inside your healthy band. | Spec 8.3 example register |
| coach.try | Note, one thing to try | Line and history | Tonight's approach was fast until {500 ft}. Next time, try slowing a little earlier, before the glide path. · You were stable by 1,000 ft on {4} of your last {5} approaches. It is your focus goal. | One thing, phrased as a try |
| coach.goaround | Note after a go-around | Line | A go-around is a good decision, not a failure. The second approach was stable at 1,000 ft. | Spec 8.3 rule 7 |
| coach.firm | Touchdown card, firm landing | Line | Firm, and inside the band for tonight. Firm at {410} ft/min, on a wet runway with a gusty crosswind. Firm is fine in those conditions. | Never "hard" |
| coach.first | Note with no history | History line | From tonight's approach alone: there is no history to compare with yet. | Spec 8.4 |
| coach.mute | Note tools | Menu | Mute · {Approach speed notes}: the numbers stay · Mute for 30 days · Mute for good | |
| touchdown.say | Touchdown card | Line under the rate | Inside the healthy band, 100 to 300 ft/min. Anywhere in the band is a good landing; softer is not better. | |
| touchdown.figures | Touchdown card | Labels | Landing rate · Touchdown point · {410} m past the threshold, about · Centreline · {2} m right of it, about · G at touchdown · Pitch · Bank · Wind · {12} kt head, {7} kt from the left | Distances say about |
| approach.title | Approach ribbon | Title and sub | Approach, from 10 nm · The two gates with a verdict each. Speed is judged by its trend, because the Fenix's approach speed can't be read. | The method is said in place |
| approach.verdict | Gate verdicts | Heading and rows | 1,000 ft: not yet stable · 500 ft: stable · Speed · Sink rate · Configuration · Path · {153} kt and still slowing | Never "unstable" |
| approach.path | Ribbon path lane | Label | Geometric 3 degree path | Where localiser and glide path can't be read |
| profile.debrief | Debrief profile | Title and sub | The flight against the plan · The profile strip, continued. The plan is the thin outline, the flown line is solid; a hollow dot is planned, a filled dot is flown. | Spec 7.3 |
| fuel.canttell | Fuel by phase, a type page | Reason | wayPoint can't read fuel on the {Fenix A320} yet. So there is no fuel graph, no fuel part in the score and no fuel note tonight. The plan's figures are still shown. | The plan's figures carry the plan tag |
| debrief.evening | Debrief, last block | Line | {36 min} from Start to pushback · Checks: {5} of {5} matched, saved at pushback. A fact, not part of any score. | Spec 8.2 |
| debrief.bar | Debrief action bar | Quiet line, a button and the primary | Report checked at {22:16Z}, as you told wayPoint. wayPoint is taking {DNV418} off VATSIM through vPilot's plugin. Done stores this flight. · Open report page · Done | The report ask's result line. See bar.disconnect in section 23 |
| debrief.first | First flight ever | Panel title and sub | Your first flight with wayPoint · Tonight is compared with the plan and the runway. Your own history starts here. | Spec 8.4 |
| insights.tabs | Insights | Tabs | Home · You · Aircraft · Airports and routes · Your evenings · Logbook | |
| insights.lead | Insights home | Headline sentence | A good week: {3} flights, every landing inside your healthy band, and stable by 1,000 ft on {two} of your {three} approaches. | One sentence, facts first |
| insights.focus | Focus goal | Name and progress | Your focus · Stable by 1,000 ft · {4} of your last {5} | In the pilot's own count, never a percentage |
| insights.when | Before there is enough history | Lines | Trends after 5 flights · Goals after 20 flights · You have {1}. · Nothing to set up. | Spec 8.4 |
| insights.milestones | Milestones | Names | {9} landings in a row in your healthy band · {100} hours in your logbook · Best landing score so far: {97} · {50}th flight · {12}th country · First landing at {EDDF} | Earned, dated, never a streak to protect |
| insights.best | Landing trend | Annotation | Best landing score, {97}: {210} ft/min | The best is the best score, not the softest landing |
| insights.squares | Stability squares | Legend | Stable · Not yet stable · Not judged | |
| insights.evening | Your evenings | Subs | {36} min: {15} min waiting for a tool, {16} min of your own time, {5} min of wayPoint's own steps. · A fact about your evenings, not part of any score. | Never "slow" |
| insights.caught | Caught list | Answers | Read again · Kept {A14} · Flew anyway · New plan · Fixed it · Tried again | The pilot's answer, as a neutral badge |
| logbook.cols | Logbook | Column heads | Date · Route · Aircraft · Block time · Landing · Score | |
| logbook.partsonly | Logbook row, first three on a type | Cell | Parts only | |
| seed.before | Insights before the first flight | Title, body, button, preview | Start with the flying you have already done · VATSIM publishes your past sessions. wayPoint can bring them in for hours, airports and the calendar. They are marked imported and never used for landing or fuel notes. · Bring in my VATSIM history · Preview: what VATSIM has | The page's one primary button. Uses the VATSIM ID already in the VATSIM connection; nothing is asked here |
| seed.after | After the import | Title and body | Your VATSIM history is in · Brought in at {18:04Z}. It counts for hours, airports and the calendar, and is marked imported everywhere. It is never used for landing or fuel notes. | |
| imported.row | A logbook row from another source | Label and cells | Imported from VATSIM · {1 h 34 min} online · – | Landing is a dash, "not recorded"; no score |
| state.data | Everywhere | State words, exactly these | Live · Plan · Computed · Stale · Not known · Checking · Matches · Doesn't match · Accepted · Saved at pushback · In another tool · Running · Starting · Didn't start · Optional · Ask open · Ask seen · Ask done · Ask skipped · Imported | Spec 9. Always the word; an icon beside it except a check (section 7) |
| state.screen | Everywhere | Screen states | First run · Empty · Loading · Ready · Needs the pilot · Sim silent · Interrupted · Service not answering · Read only · No plan | Spec 9 |
| state.service | A source didn't answer | Title, line, button | {VATSIM} didn't answer · Your history could not be read at {18:02Z}. Your own logbook is all here; nothing is lost. · Try again | Neutral, never red |
| state.simoff | Insights with the sim off | InlineNote | MSFS is off. Everything here comes from your own logbook and is complete. | |
| measure.button | Panel heads | Ghost button | How measured | Source, age, method; a limit in the foot where there is one |

## 25. First run, Flows, the editor and the side paths (round 8)

Source: owner statements 28 and 29; product-spec 3, 4.4, 6.2 to 6.4, 7.4; work-order items A6, A8, A9, C11 to C14, D2, D3. Screens 01, 02, 03, 06, 04 frames 34 to 37 (32 to 35 before round 11), 10 frame 4. Round 10 changed the words of the first run and the Flows page: where a row below disagrees with section 26, section 26 holds. `{}` = variable.

| Key | Where | Component | Text | Note |
|---|---|---|---|---|
| first.welcome | First run, Welcome | Title, lead, count | **Welcome to wayPoint** · wayPoint carries your evening through your tools and asks you only for what only you can do. · 4 short steps, about 2 min. Every one can wait. | |
| first.steps | First run, step list | Steps | Your scenarios · Found on this PC · Your identifiers · Look and units | "Step {n} of 4 · Next: {step}". Who loads fuel and boards is added only when two or more loaders are found |
| first.flows | Step 1 | Title, note | **Which scenarios will you fly?** · Pick any. {Two} picked: the tools behind them need {three} identifiers; wayPoint asks for those next and for nothing else. Change the tools behind a scenario later on the Flows page. | |
| first.flow.needs | Step 1, a scenario card | Last line | Needs your {airline's site address, SimBrief name and VATSIM ID} · Needs nothing | |
| first.found | Step 2 | Title, lead | **Found on this PC** · Nothing to grant and nothing to type. Untick what you don't use. | |
| first.ids | Step 3 | Title, lead | **{Three} short values** · One for each tool your scenarios read. wayPoint never asks for a password. | Owner 28: asked here only |
| first.id.simbrief | Step 3, SimBrief | Benefit, where, label, state | The plan and its waypoints, the prefilled planning page, the filing link. · The name you sign in to SimBrief with, or the Pilot ID on its Account Settings page. · SimBrief name or pilot ID · Latest plan there: {LBSF to EDDF}, made {13 Dec 18:40Z}. | Placeholder "your SimBrief name" |
| first.id.vatsim | Step 3, VATSIM | Benefit, where | Filing check, connect check, ATIS, who is online, your squawk. · Your VATSIM ID is the number you sign in to VATSIM with. | |
| first.id.airline | Step 3, airline site | Benefit, where, state | The booking page and the report page, opened for you. · Open your airline's site in the browser and copy the address from the address bar. · You sign in on the airline's own page, never here. | |
| first.id.skipped | Step 3, a skipped identifier | State line, button | Skipped. {Both scenarios} will say Finish setup for this scenario. Add it any time in Settings, Plugins. · Add it now | Ask-skipped look, never amber |
| first.loader | Only with two or more loaders | Title, lead, note | **Who loads fuel and boards?** · wayPoint found {two} loaders. Pick the one you use; it watches that one and sends nothing. · You can change this per flow on the Flows page. | |
| first.look | Step 4 | Title, lead, note | **Look and units** · Optional. Change them any time in Settings. · Times are always Zulu in flight; local time lives on the airport cards. | |
| first.done | Done | Title, lead | **You are set** · wayPoint opens on Start with {vAMSYS online on VATSIM} featured. Type where you are going and press Start. | |
| first.done.skipped | Done, an identifier skipped | Note | Nothing is missing for wayPoint itself. A scenario that needs the {VATSIM ID} says so on Fly and sends you to Settings, Plugins; it never asks for it there. · In the list: {Both online scenarios} say Finish setup for this scenario until you add it in Settings, Plugins | 1.0.13: Settings, Plugins, in the place of Connections and Flows |
| flows.sub | Flows page | Sub line | The tools behind each scenario, in the order wayPoint works them. You pick a scenario on Home. | R10; was "A flow is a kind of evening and its steps in order." |
| flows.verbs | Flows page, per tool | Verb | Does · One press · Asks you | Round 11, spec 4.6. Legend: wayPoint does it · One press from you · Asks you: the tool gives no way in. Under the tool, a gap in plain words: wayPoint can't press this for you: {Pegasus} has no way in. The step kinds of the editor and of Every step stay Starts · Opens · Asks · Checks · Waits for, with Does and One press for the steps of spec 4.6 |
| flows.builtin | Flows page | InlineNote | Swap a tool or leave one out, and wayPoint keeps the change as your own flow under that scenario. The built-in flow stays as shipped. | R10. Assumed, Q4 |
| flows.item | A scenario and its flow | Badge, meta, actions | Scenario · Your flow · Last flown {6 Dec} · {9} flights · Every step · Make your own · Edit | R10. Edit on own flows only; was Built-in · Yours · Steps · Duplicate |
| flows.tablet | Flows and editor on the tablet | InlineNote | Read only on the tablet. Changes are made on the PC. | |
| edit.kinds | Editor, add a step | Kind and limit | **Start a program** Any program on this PC. wayPoint starts it and sees that it runs. · **Open a page** A web address, opened in your browser. wayPoint can't see what you do there. · **Ask me** Your own words. Closes when you tap Done. · **Check** From the list of things wayPoint can read. No checks of your own. · **Wait for** A signal wayPoint can see: the sim ready, the plan, the filing, GSX. | |
| edit.limits | Editor | Limits | Steps run in order. There are no conditions and no scripts to write. · A step that needs you never holds the later ones. · wayPoint never clicks inside a tool. It starts programs, opens pages, checks what it can read, and asks you. | |
| edit.step.program | Opened step, a program | Limit | wayPoint starts the program and sees that it runs. It never clicks or types inside it. If it is already running, wayPoint leaves it alone. | |
| edit.step.ask | Opened step, an ask of your own | Limit | wayPoint can't see whether your own ask was done, so it closes only when you tap Done. Not this time always works, and the ask never holds the steps after it. | |
| edit.step.off | A step switched off | Row line | Switched off: skipped on your next flight, kept in place | |
| side.silent | Sim stops answering | Banner | **MSFS isn't sending data** since {20:46Z}. Values read from the sim stopped at that moment; plan values stay. | Sim silent state |
| side.crash | Recovery sheet | Title, line, buttons | **MSFS stopped at {20:47Z}** · wayPoint saved the flight up to that moment. · End as incomplete… · Resume flight | |
| side.resume | Resume | Quiet ask, toast | **Load the Fenix at the last position** · In MSFS, on the world map. · wayPoint will see it · **Recording again** The Fenix is back near where it was. {20:47Z} to {21:05Z} is marked not recorded. | |
| side.restart | wayPoint restarted in flight | Toast | **Picked up your flight** wayPoint was closed from {20:47Z} to {20:49Z}. Those {2 min} are marked not recorded. | |
| side.runway | Runway change (C11) | Banner | **{EDDF} now landing {07R}.** Plan says {25L}. Re-brief in the aircraft. | Advisory, never an alarm |
| side.divert | Diversion | Dialog title, banner | **Divert** · **Diverting to {EDDK Cologne Bonn}** since {22:03Z}. {EDDF} stays on the strip as the planned destination. | Fuel at the new arrival: wayPoint doesn't read fuel yet |
| side.return | Return to stand | Ask, done | **You are back on stand** · Continue this flight from Prepare, or end it. · wayPoint can't see this | |
| side.away.offline | Away mode, offline | Dialog | **Away mode** · This is an offline flight, so nobody is waiting for you on a frequency. · wayPoint pauses the sim at the plan's top of descent, {21:36Z}, {1 h 03 min} from now. · It never unpauses. You continue in the sim when you are back. · A sound on this PC {10 min} before, at {21:26Z}. · Not now · Turn on away mode | |
| side.away.online | Away mode, on VATSIM | Banner | **Under ATC, ask the controller before you leave.** You are on VATSIM as {DNV418}. | No pause on the network |
| side.paused | Paused by away mode | Banner | **Paused at top of descent** since {21:36Z}, by away mode. wayPoint never unpauses: continue in the sim when you are back. | |
| side.justfly.strip | Free flight, profile strip | Strip words | No plan: the line draws itself as you fly · Arrival shown after landing | |
| side.self-start | Recording started without Start | Banner | **wayPoint started recording by itself** at {19:38Z}: engines started at {LBSF} with no flight open. Nothing else was started. | |
| side.plan-belongs | Free flight, a plan appears | Ask | **Does this SimBrief plan belong to the flight?** · Route {LBSF to EDDF} · Aircraft {A320} · Made {19:20Z} · wayPoint can't know this | |
| prepare.justfly | Prepare, Free flight | Vital, sheet line | Recording · From engine start · Nothing to press. wayPoint sees the engines and the first movement. · Free flight has no asks. | |
| conn.skipped | Connections, an identifier skipped at first run | Row state | Not added yet | Violet, the field open in the row, Save |

## 26. Scenarios, flows and booking inside wayPoint (round 10)

Source: owner statements 31 to 33; product-spec 2, 4.5, 6.2 to 6.4; integrations 1. Screens 08, 01 frames 2, 6 and 7, 02, 03, 04 frames 1 to 6, 30 and 34, 10 frames 1, 5 and 6. `{}` = variable.

**Two words.** A **scenario** is what the pilot picks: the kind of flight. A **flow** is the tools behind a scenario and the order wayPoint works them in. Write "pick a scenario", "this scenario needs", "both scenarios"; write "its flow", "your own flow", "in flow order", "the flow behind {scenario}". Never "pick a flow", "which flows will you fly", "start a flow". The nav rail label stays "Flows".

**Booking.** wayPoint may say it books only where spec 4.5 lets it: through vAMSYS, for the signed-in pilot, where the airline's owner has enabled wayPoint. It never says it cancels a booking, presses Generate, or files a report other than through Pegasus's own buttons. A refusal is quoted in vAMSYS's own words, and the line says that nothing was booked.

**The asks, first to last, vAMSYS online on VATSIM.** Mode 1 (the airline has enabled booking inside wayPoint, the pilot is signed in): Choose your aircraft and book · Generate the plan (one press) · Import the plan in the Fenix · Check your report on the airline site. Between them wayPoint does its own steps and lists them with their time (statement 58): Filed on VATSIM, Loaded {XA-DNA} at {LBSF}, Started the flight in Pegasus, Connected to VATSIM as {DNV418}, Off VATSIM. "Load the Fenix at {LBSF}", "Connect to VATSIM in vPilot" and "Start your flight in Pegasus" exist only as fallbacks (section 23). Mode 2: the first two are one ask, "Book {LBSF} to {EDDF} in vAMSYS" (ask.1.book, section 23); the rest is the same.

| Key | Where | Component | Text | Note |
|---|---|---|---|---|
| start.behind | Start, every scenario card | Label, link | The tools behind it · See its flow | The link opens the Flows page at that scenario |
| start.mode | Start, vAMSYS scenario cards | One quiet line | Books inside wayPoint · Opens your airline's booking page | Spec 4.5: one or the other, never both |
| start.who | Start, each scenario card | One line | Your airline's flight, on the network. You book in vAMSYS; wayPoint files, starts and connects. · Your airline's flight, without a network. You book in vAMSYS; wayPoint starts your apps. · wayPoint fills in the plan and the filing and connects; you press Generate. · wayPoint fills in SimBrief, starts your tools and loads the aircraft; you press Generate. | Round 11, spec 4.6. Where the airline has not enabled booking: You book; wayPoint starts your tools, loads the aircraft and connects. Never claims the Fenix import or Pegasus |
| start.vamsys.books | Start, vAMSYS cards, mode 1 | Quiet line | Start shows the aircraft you can take from {LBSF} to {EDDF}. You book here, and nothing is typed twice. | |
| start.own | Start, the pilot's own flow | Tag, line | Your flow · {SimBrief offline} on your own flow: {charts started, one ask of your own}. | Names the scenario it belongs to |
| start.flows.link | Start, page head | Link | The flows behind them | |
| ask.1.choose | At Start, vAMSYS scenarios, mode 1 | Ask, seen | **Choose your aircraft and book** · wayPoint places the booking on your vAMSYS account. Nothing is typed twice. · Closes when vAMSYS confirms it · Choose aircraft | Opens the booking sheet. In the queue: Booked {19:07Z} |
| ask.1.make | Booked | Ask, seen, one press | **Generate the plan** · **One press.** The dispatch page is filled in from your booking: press Generate. · Nothing is read until you press · Open dispatch page · I've generated it | Was "Make the plan". The Plan value beside it says what is filled in: Filled in for you: {XA-DNA}, {DNV418}, off blocks {19:40Z}. |
| book.title | Booking sheet | Title, sub | Book this flight · {Danube Virtual} · on your own vAMSYS account | |
| book.aircraft | Booking sheet | Label, source | Aircraft · From your earlier bookings and favourites | |
| book.aircraft.note | An aircraft | One line | You flew it {4 times} · you left it at {LBSF} on {13 Dec} · You flew it twice · last on {30 Oct} · One of your favourites · not flown yet | From the pilot's own history only |
| book.facts | Booking sheet | Labels | Departure {19:40} Z · in {34 min} · Network {VATSIM} · from the scenario · Callsign {DNV418} · Flight number {418} · set by the airline | Only the time is a field |
| book.source | Booking sheet | InlineNote | vAMSYS gives wayPoint no fleet list, so these are the aircraft from your own bookings and favourites. For another one, open the booking page. | Says why the list is short |
| book.actions | Booking sheet | Buttons | Book flight · Not now | Book flight is the one primary |
| book.done | Booked | Toast | **Booked {DNV418}, {LBSF to EDDF}, {XA-DNA}** · vAMSYS confirmed it: departure {19:40Z}, on {VATSIM}. | The header then shows the callsign and the aircraft |
| book.refused | vAMSYS refused | Callout, amber | **vAMSYS did not take the booking** · vAMSYS says: "{You have unread NOTAMs. Read them before you book a flight.}" Nothing was booked. Read them on your airline's site, then try again. · Open NOTAMs page · Try again | vAMSYS's own words in quotes; never red |
| book.noroute | Route never flown | Line and reason | **wayPoint cannot find this route in your history** · It can book only routes you booked before or marked as a favourite: vAMSYS gives it no route list. Book this one on your airline's page. Once it is in your bookings, wayPoint can book it here next time. · Open booking page | Open booking page is the way on |
| book.enable | Prepare, mode 2, once | Quiet line, link | Your airline can enable booking inside wayPoint. Copy a note for your airline's staff | Never a warning, never repeated |
| note.title | Note sheet | Title, buttons | A note for your airline's staff · Copy note · Close | wayPoint sends nothing itself |
| note.text | Note sheet | Text to copy | Hello. I fly our flights with wayPoint, a flight companion app for the sim. It can place my bookings through vAMSYS, so I type the route once. To enable it: in Orwell open Settings, API, API v3, add wayPoint as a Pilot API client, and ask the airline's owner to activate it. It is read and book for each pilot's own account only. A pilot signs in on vAMSYS's own page; wayPoint then reads that pilot's bookings and places a booking for them. It sees no other pilot, changes no airline settings, and never cancels a booking or files a report. Thank you. | The Orwell path is an example from integrations 1 |
| conn.vamsys.adds | Connections, vAMSYS sign-in | Row | vAMSYS sign-in · Booking inside wayPoint: type the route once, pick the aircraft here. · Both vAMSYS scenarios | |
| conn.vamsys.in | Signed in | State, action | Signed in · Sign out | |
| conn.vamsys.notyet | The airline has not enabled it | State, line, action | Not enabled by your airline yet · Until then wayPoint opens your airline's booking page. Nothing is missing. · Copy a note for your airline's staff | Grey, an hourglass; never an error, never counted |
| conn.vamsys.out | Not signed in | State, button, line | Not signed in · Sign in with vAMSYS · Opens vAMSYS's own page in your browser. wayPoint never sees your password. | |
| conn.vamsys.wait | Signing in | Line, link | Waiting for you in the browser, on vAMSYS's own page. Come back here when you have signed in. · Open the page again | |
| first.signin | First run, after the identifiers, a vAMSYS scenario picked | Title, lead, row, buttons, note | **Sign in to vAMSYS** · Optional, and only once your airline enables wayPoint in vAMSYS. Until then you book in vAMSYS, in wayPoint's window. · In your browser, on vAMSYS's own page. wayPoint never sees your password. · Sign in with vAMSYS · Skip · Skip it and nothing is missing: wayPoint opens your airline's booking page instead. You can sign in any time on Connections. | Not a counted step |
| first.signin.notyet | The same, the airline has not enabled it | Lead, line, action, note | Not yet for your airline. There is nothing to do here. · {Danube Virtual} has not enabled this yet. Nothing is missing: wayPoint opens your airline's booking page and picks up from there. · Copy a note for your airline's staff · When your airline enables it, the sign-in appears on Connections. | Continue stays the primary |
| flows.item.uses | Flows page, a scenario | Line | {Airline pilot on the network} · its flow: {9} tools, in this order | |
| flows.adjust | Flows page, a tool | Actions | Swap · Add another program... · Can be swapped · Can be left out | The last two on the tablet |
| flows.variant | Flows page, the pilot's own flow | Line, badge | Your copy of the flow above. Two things differ; the rest is the same. · Added | |
| flows.sheet | Every step | Title, sub, note | The flow behind {vAMSYS online on VATSIM} · {19} steps, in order · built-in · The built-in flow stays as shipped. Make your own to change a copy. | |
| edit.supports | Editor, beside the name | Line | Supports the scenario {SimBrief offline} · a copy of its built-in flow · last flown {6 Dec} | |

## 27. The new organisation: Fly, Flows, Logbook, Settings (round 12)

Owner, statements 53 to 58. Four places on the rail, in this order and these words: **Fly · Flows · Logbook · Settings**. "Home", "Start", "Flight", "Insights" and "Connections" are no longer place names (Insights stays the name of the tabs inside Logbook). One bar under the header; nothing at the foot of the screen. Nobody approves anything: wayPoint files on VATSIM, connects vPilot through its plugin and handles Pegasus, each on from the start and each with a switch. This replaces every "you press Submit" and "waits for approval" string above for those three steps.

| Key | Where | Component | String | Note |
|---|---|---|---|---|
| fly.bar | Fly, flight and aircraft picked | Action bar title, sub, primary | **Ready. Next: book in vAMSYS.** · vAMSYS opens in wayPoint's window. Your apps start once the flight is booked, planned and filed. · Dispatch | The sub names only what this scenario does |
| fly.bar.simbrief | SimBrief on VATSIM | Sub | wayPoint makes the plan in SimBrief, files on VATSIM and starts {4} apps. | |
| fly.bar.free | Free flight offline | Sub | No plan. wayPoint starts the sim and {2} apps and records the flight. | |
| fly.bar.busy | After Dispatch | Title, sub, primary | **Dispatching {DNV418} · {XA-DNA}** · Booked on vAMSYS {19:06Z} · making the plan in SimBrief · Dispatching | One step at a time, past tense with the time once done |
| fly.profile | Fly, beside the aircraft, SimBrief | Cell, list | SimBrief profile · Default · Yours · From SimBrief | Default is always there. A list that can't be read says so and Default stays |
| conn.vamsys.book | vAMSYS account and the first run's airline field | Switch, help | Book for me in vAMSYS · wayPoint reads your airport and flights and books when you press Dispatch. vAMSYS's rules don't allow unauthorised automated access, and wayPoint has no approval from them yet, so your account could be affected. | Word for word; never shortened |
| conn.simbrief.make | SimBrief account | Switch, help | Generate the plan for me · wayPoint opens SimBrief in a window you can see, checks the values it filled in and presses Generate Flight once. Off, you press it there. | |
| conn.vatsim.file | VATSIM, in the catalogue | Help | File the plan for me · wayPoint fills in your filing at myVATSIM and presses File Plan once, when every value matches your plan. You sign in on VATSIM's own page. | The switch is in Flows |
| conn.account | The account sheet, gone since 1.0.13 | | Track on VATSIM Radar | Its fields and sign-ins are in Settings, Plugins (set.plugins.*), its "for me" switches on the lines of Flows (flows.line.forme). Track on VATSIM Radar stays in the menus of the flight header only |
| limit.met | A press past wayPoint's own limit | Line | wayPoint has asked {SimBrief} as often as it may for now. Try again at {18:40Z}. | Always with the time |
| fly.bar.none | No flight picked | Title, sub | Pick a flight · Flights come from your airline on vAMSYS. | Dispatch disabled |
| fly.source | Fly and Flows, the two switches | Segmented | vAMSYS · SimBrief · Free flight | Each has its own draft on Fly; nothing typed in one shows in another |
| fly.network | Fly and Flows | Segmented | VATSIM · Offline | Not shown for a free flight |
| fly.airport | SimBrief and free flight, two fields | Label, placeholder, note | From · To · Code, city or airport · {Exampleton} where your aircraft stands · where you landed last · May stay empty: fly anywhere. | Clear From, Clear To, Swap From and To |
| fly.airport.flight | vAMSYS, To on the pass | Label, placeholder, note | To · City, code or callsign · comes from the flight you pick · {2} flights match. Pick one on the left. · from the flight you picked · No flight of your airline matches. | Narrows the list of flights; the matches stand under the field too |
| fly.airport.back | Under From, when it is not the suggested airport | Text button | Back to {XEXA} | Read out: Back to {XEXA}, where your aircraft stands. |
| ask.connect.taken | Connect to VATSIM, another pilot is online with the callsign | Ask, filled | {WPT101} is already online, flown by someone else · wayPoint keeps looking and connects when the callsign is free. Or press Connect anyway. · Connect anyway / wayPoint keeps looking. Nothing to press. | 1.0.6. The check "Callsign on VATSIM" reads Differs with the same sentence. It goes by itself when the callsign is free. No Connect anyway where wayPoint doesn't connect |
| ask.connect.canttell | The countdown, VATSIM's data not read for 60 s | Line, in front | Can't tell if {WPT101} is free: VATSIM's data can't be read. | 1.0.6 |
| flight.atc | Flight page, first card beside the values; on a phone above them | Card, ghost button | ATC is calling you · {EDDF_APP} · {120.805} · {20:31}Z · {the text as sent} · SELCAL from {EDDF_CTR} · {120.805} · {20:31}Z · Clear | 1.0.6. Newest first, at most 5, each for 10 minutes. No frequency on a private message or when it can't be read. Never another pilot's message |
| flight.off | Flight page, while the connection to VATSIM is gone after off blocks and wayPoint did not end it | Banner, needs you | You are off VATSIM since {20:31}Z. wayPoint doesn't see why. Check vPilot and connect again. | 1.0.6. Goes when you are connected again |
| away.leave | Flight page bar, VATSIM flight in cruise and connected, left of More | Ghost button | Step away | 1.0.6. One press when no controller covers the aircraft |
| away.ask | The press, a controller covers the aircraft, or it can't be told | Ask, filled, ghost | Tell the controller before you leave · {LOVV_CTR} · {134.350} is online here. VATSIM asks for their permission first. / Step away from VATSIM · wayPoint doesn't know if a controller covers you. If one does, tell them first. · Disconnect now · Stay connected | 1.0.6. Not saved: wayPoint can't save this, so it did not disconnect. On an airline flight both lines, and the away bar for a minute, add: Your airline may not count time off VATSIM. |
| away.leaving | Until vPilot is off | Line / ask, ghost | Leaving VATSIM · wayPoint asked vPilot to disconnect. / Disconnect in vPilot · vPilot did not disconnect. wayPoint will see it when you have. · Stay connected | 1.0.6. The second without the plugin, on a refusal and after 30 s |
| away.bar | While away | Header badge, ask, filled | Away, offline since {20:31}Z · Top of descent in {42 min} · Next ATC {LOVV_CTR}, likely in {25 min} · I'm back | 1.0.6. Also: Top of descent: not known · Next ATC: not known, {why} · No ATC seen online ahead · {LOVV_CTR} is online where you are · Your aircraft has started down |
| away.check | After I'm back, before the connect | Line / ask, filled, ghost | Checking VATSIM · Looking who is online here. / {WPT101} is already online, flown by someone else · Press I'm back again when it is free. · Connect anyway / vPilot is connected as {WPT205} · Connect now ends that and connects {WPT101}. · Connect now / {LOVV_CTR} is online here · {134.350} · VATSIM asks you to agree your return first: connect as an observer in vPilot and message them. · Connect now / You are an observer as {WPT101_OBS} · When {LOVV_CTR} agrees, press Connect now. wayPoint ends the observer connection and connects your flight. / wayPoint doesn't know who is online here · Look at vPilot's controller list before you connect. · Stay away | 1.0.6. Nothing in the way: no stop, the press connects |
| away.connect | The connect | Line / ask with values to copy | Connecting as {WPT101} · wayPoint asked vPilot to connect. / Connect in vPilot · {the reason, as in ask.connect} / wayPoint can't tell the aircraft type: connect in vPilot. / vPilot does not take this callsign: connect in vPilot. / wayPoint goes on once you are connected. · Callsign · Type · Stay away | 1.0.6. The last line also when the connection ended before the plan was found |
| away.plan | Connected again | Line / ask, filled, ghost | Back on VATSIM as {WPT101} · Looking for your flight plan. / A plan is filed, not attached yet. / Can't tell if your flight plan is attached · VATSIM's data can't be read. wayPoint keeps looking. / Your flight plan on VATSIM has changed · It now reads {route}. When you left it read {route}. · Keep this plan · File SimBrief's plan / Your flight plan is no longer on VATSIM · When you left it read {route}. SimBrief's plan says {route}. · File SimBrief's plan · File it myself / wayPoint does not file this one. It will see yours. · File it myself / Carry on without it | 1.0.6. Carry on without it ends the return (away.done); it is the other way beside every line but the first and Keep this plan. After File it myself the first line too has File it myself and Carry on without it, and File it myself takes the place of File SimBrief's plan beside Keep this plan. Where the route is the same, the first thing that differs stands in its place: level {27000} |
| away.filing | Filing once more in the return | Ask | Filing your flight plan again · {the filing lines} / Can't tell if the plan was filed. · VATSIM does not show it yet. wayPoint keeps looking. · Look at myVATSIM · Carry on without it | 1.0.6. The second 3 minutes after the one press. Carry on without it also where the filing lines have a button |
| away.done | Two minutes after the return | Line | Back on VATSIM as {WPT101}. Check your squawk: {4521} as last assigned. Online here: {LOVV_CTR 134.350} / nobody / not known. | 1.0.6. Without an assigned squawk: Check your squawk. |
| away.over | A press that no longer applies, such as from a second device | Alert | That no longer applies. Look at the flight page. | 1.0.6 |
| ahead.atc.here | Ahead, VATSIM flight, taxi out to approach | Row | {EDGG_CTR} · {Langen} · {136.130} · you are likely in it | 1.0.6. The callsign as VATSIM has it and the outline's name, never a made-up radio name |
| ahead.atc.next | The same, for the next one or two on the route | Row | {LOVV_CTR} · {Wien} · {134.350} · likely · {120} nm · {10} min | 1.0.6. Minutes from 50 kt on. The arrival airport's stations are not repeated here |
| ahead.atc.none | Nobody here or ahead | Row | No ATC seen online ahead · VATSIM's data, read {just now} | 1.0.6 |
| ahead.atc.canttell | What is ahead is not known | Row | Next ATC: not known · VATSIM's data can't be read. / You are more than 50 nm from the plan route. / The plan has no route to place you on. / The aircraft doesn't report its position. | 1.0.6. "In it now" still shows when only the route is missing |
| ahead.atc.unplaced | A centre or approach without an outline, named like the area you are in | Quiet row | {EDUU_Z_CTR} is online near you; its area is not in wayPoint's sector data | 1.0.6 |
| ahead.atc.measure | Beside the title Ahead | Popover | Outlines: VATSpy data {v2612.1}, SimAware TRACON {v1.2.16}. No heights: likely only. | 1.0.6 |
| fly.airport.none | SimBrief and free flight, under an empty From | Note | wayPoint doesn't know where your aircraft stands. Type the airport. | 1.0.6 |
| fly.airline.elsewhere | vAMSYS, under where the airline has you | Line | vAMSYS has you at {XEXA}. Your aircraft stands at {XEXC}. · No flight from {XEXC} on vAMSYS. | 1.0.6. The second part only when the whole list was read and has none |
| fly.report.unsent | Fly after Fly on from here, until Dispatch | Banner, needs you | The report for {WPT101} was not seen as sent. Check Pegasus before you book. | 1.0.6. Without the callsign when it is unknown |
| fly.still.connected | Fly after Fly on from here, its disconnect could not be saved or sent, until vPilot is off or Dispatch | Banner, needs you | {WPT101} is still connected: disconnect in vPilot. | 1.0.6 |
| ask.filing.connected | Submit the filing, the callsign of the flight before still on VATSIM | Line | You are still connected as {WPT101}. Disconnect in vPilot: wayPoint files after that. | 1.0.6. No filled button; it goes on by itself |
| debrief.next | Debrief bar of the flight just flown | Line, ghost button, primary | The flight is saved. · The report was not seen as sent. Send it in Pegasus first. · Fly on from here also disconnects {WPT101} from VATSIM. · Fly on from here · Done | 1.0.6. Not in a debrief from the Logbook |
| fly.airport.wrong | Under a field | Alert | wayPoint doesn't know {ZZZZ}. · No airport matches “{text}”. · Pick one from the list. · No airport names: wayPoint isn't answering. · From and To are the same airport. SimBrief needs two. | The last one for SimBrief only |
| fly.plan | SimBrief, the plan already made | Card | Your SimBrief plan · Already made · In use · Made {09:52Z} · Use this plan · Don't use it | Its values on the pass are tagged plan |
| fly.connect | A scenario that is not set up | Row | Not connected yet · Connect vAMSYS · Connect SimBrief · Connect VATSIM · Connect | In place of the scenario's content |
| fly.flights | Flights list | Title | Flights from {LBSF} · Your routes from {LBSF} (SimBrief) · Where to (free flight) | |
| fly.flight.row | Flights list | Row | {19:40} · {EDDF} · {DNV418} · {Frankfurt} · {A320, A321} · {2 h 09} | Types are the ones the airline allows |
| fly.aircraft | Aircraft list | Title | Aircraft for {DNV418} · Aircraft in your sim | |
| fly.aircraft.why | Aircraft row, meta | Line | Your last aircraft · Flown {twice} · Booked by another pilot | The last one is not pressable |
| fly.flights.cant | Flights list, no session | Empty state | **Can't read your airline's flights** · You are not signed in to vAMSYS. · Sign in to vAMSYS | Never a guessed list |
| fly.summary | Summary line | Labels | Departure · Passengers · Level · Alternate · Fuel · Change | A value left to a tool: "By SimBrief"; missing: "With the plan", "From your booking", "Not on the plan" |
| flows.bar | Flows | Title, sub, action | **{Airline flight on VATSIM}** · What happens, in which order, and which apps do it · Add an app | |
| flows.head | Flow card head | Line, badge, actions | {vAMSYS online on VATSIM} · Scenario · Last flown {13 Dec} · {31} flights · Every step · Make your own | |
| flows.order | Flow lines, the start order | Captions, buttons, foot | Before MSFS · After MSFS is ready · Move {Active Sky} up · Move {REX Atmos Core} before MSFS · This is the order wayPoint suggests. It is the same in every flow. · This is your own order. It is the same in every flow. · Use the suggested order | Changed on the PC only |
| flows.line.does | Flow line | Line | wayPoint starts it and waits until it is ready (MSFS) · wayPoint starts it · wayPoint books the flight · You book in vAMSYS, in wayPoint's window · wayPoint makes the plan in SimBrief · You press Generate in wayPoint's window · wayPoint files the plan · wayPoint connects you through its plugin · wayPoint starts, completes and submits the flight · You import the plan; wayPoint reads its state · Start with the sim; wayPoint follows boarding | Who does it, in words |
| flows.line.off | A take-over switched off | Line | You file; wayPoint opens VATSIM's form filled in · You connect in vPilot · You start and submit in Pegasus | The line goes quiet |
| flows.line.state | Flow line | State word | Not found · Not added · Not signed in · Sign-in not checked · Signed in · ID saved · Key …{WXYZ} | Icon and word, beside the name. Words only where the pilot must know or act: "Found" is not shown, a screen reader still hears it (1.0.12) |
| flows.line.action | Flow line | Ghost button | Account (a service) · Swap (an app) | Since 1.0.13 Account is a link to that service's row in Settings, Plugins, opened |
| flows.line.forme | An opened flow line | Switch with its help | Book for me in vAMSYS · wayPoint reads your airport and flights and books when you press Dispatch. vAMSYS's rules don't allow unauthorised automated access, and wayPoint has no approval from them yet, so your account could be affected. · Off, you pick the flight and book it yourself, in wayPoint's window. · Connect vPilot for me · wayPoint connects vPilot when your filing is on VATSIM and you are at the gate, and disconnects it once you are parked. Each after a countdown you can stop. | 1.0.13. The words on the vAMSYS account always stand beside its switch, never in a tip. The others use the line's own switch |
| flows.line.vpilot | The opened vPilot line, under its switch | Line | wayPoint's plugin is in vPilot. · It works from vPilot's next start. · vPilot is running: wayPoint changes its plugin once vPilot has closed. · This build of wayPoint holds no vPilot plugin. · wayPoint can't find vPilot on this PC. · Another file of that name is in vPilot's Plugins folder: wayPoint leaves it alone. · wayPoint couldn't change vPilot's Plugins folder. | One at a time; conn.vpilot.older (§28) goes before all |
| flows.line.forme.note | Flow line, switched on | Line | wayPoint makes the plan · wayPoint starts it and connects it after a countdown · wayPoint handles it · wayPoint submits it in Pegasus | 1.0.13 |
| flows.line.open | Flow line of an app or a program | Ghost button, controls | Change (on a phone or tablet, for the pilot's own apps: Details) · Start it · When · With wayPoint, Before MSFS, After MSFS is ready · Close after the flight · Start options (optional) · Take off every flow · wayPoint keeps its options and the file you approved, and the app stays under Add an app. · {Not running} · Changes are made on the PC | Opens in place, one line at a time (1.0.12). Options and Take off every flow only for an app the pilot added. Never "Remove": nothing is forgotten by it |
| flows.line.forget | The opened line of an app the pilot added, under Take off every flow; and under its row in Add an app, once it is off (flows.apps) | Line, ghost button; then a question in its place, two buttons | wayPoint forgets its options and the file you approved. It asks first. · Forget this app · Forget {Example Tool}? wayPoint forgets its start options, where its file is and the file you approved, on this PC. The app itself is not removed or closed. Flights you have flown keep its name, and a copy you saved earlier with Reset still holds its options. · Keep it · Forget it | 1.0.13. On the PC only. Nothing is sent before Forget it; Esc, Keep it and shutting the line send nothing. The question names what goes and what stays |
| flows.line.left | Flow line of an app that stayed open | Line | Still open: {didn't close} | The closing line's reasons |
| flows.mains | Foot of the flow | Two switches | Start my apps and MSFS · Close my apps when MSFS closes | |
| flows.apps | Add an app (the bar's press, and Locate) | Dialog title, tabs, actions | Add an app · Found · Installed · Running now · Browse · Scan again · Cancel · No other app was found. Look under Installed, Running now or Browse. · Changes are made on the PC. | It adds, and it forgets an app the pilot added before and took off: flows.line.forget, with the same words, under that app's row alone (1.0.13). First run, last step: the card Your apps, with Scan again and Add your own |
| log.bar | Logbook | Title, sub, action | **VATSIM history** · Brought in {13 Dec} · {31} sessions · Not brought in yet. Your past sessions can start your logbook. · {31} sessions brought in just now · Bring in VATSIM history · Bring in again | Round 14: the place name shows once, in the header; the page heading is for screen readers only. Bring in is the primary only before the first flight |
| set.bar | Settings | Title, sub, side tabs | Settings · How wayPoint looks, opens and tells you things. What it does for you is in Flows. · Appearance · Window · Notifications · Plugins · Phone and tablet · Logbook · Reset · About | The pages in a column on the left in setup order, Reset apart at the foot; below 760 px a scrolling row |
| set.page | Settings, each page | Title, sub | Appearance · Wallpaper, transparency, tips and movement. · Window · How the wayPoint window opens and closes. · Notifications · Which Windows notifications wayPoint sends. · Phone and tablet · Open wayPoint on a phone or tablet on your Wi-Fi. · Reset · Start wayPoint again from the beginning. · About · The version, the source code and whose data wayPoint uses. | The page name and its one line head the right column |
| set.look | Appearance | Rows | Appearance · Wallpaper · Tint colour (Theme · Blue · Green · Amber · Violet) · Tint strength (0 % to 90 %) · Plain background in flight | Thumbnails: None, the six, Your own picture |
| set.window | Window | Rows | Open wayPoint when Windows starts · Show on · Close my tools when MSFS closes | |
| set.look.charts | Appearance, last row | Switch row, on | Show the Charts button · Opens tonight's route in Navigraph Charts, in your browser. Needs your own Navigraph account. | 1.0.6 |
| set.window.awake | Window, below "Keep wayPoint on top" | Switch row, on | Keep the PC awake during a flight · From Dispatch until 30 minutes after you park. The screen may still turn off. | 1.0.6. On a phone or tablet both rows are greyed: Window settings are changed on the PC. |
| set.tablet | Phone and tablet | Rows | Open on a tablet · Copy · Touch sizes on the tablet · Tablets can press Dispatch | |
| set.pin | Phone and tablet, PIN | Rows | PIN · Not set · Set a PIN · Lock after · Lock now | Lock after and Lock wait until a PIN is set |
| set.reset | Reset | Card, rows | Reset wayPoint · Reset settings · Erase everything · Nothing on vAMSYS, SimBrief or VATSIM is cancelled. The sim, your tools and the vPilot plugin stay. | "The aircraft profiles you added" is the last line of what Erase everything takes (1.0.13); Reset settings leaves the files and switches them all off. Set apart at the foot of the column (was General) |
| set.plugins | Settings, Plugins | Title, sub, group titles | Plugins · Your accounts, the apps wayPoint uses and the aircraft it knows. · Networks · The online services wayPoint works with. · Apps on this PC · On, wayPoint uses the app. Whether wayPoint starts and closes it is in Flows. · Aircraft | 1.0.13. The switch of an app or an own profile reads out "Use {vPilot}"; on Flows the same app's switch says beside it "wayPoint starts it" or "You start it". One surface per group. A row: drawing, name, state, what it gives. Names and lines come from the plugin itself |
| set.plugins.state | Settings, Plugins, beside the name | State word | On · Off · Not found on this PC · Not set up · Sign-in needed · Failed · Not used | On is the word alone. The others have their mark: power, triangle, plug, hand, cross, triangle. Off, Not set up and Not used are grey. Not used is only a file of the pilot's own that wayPoint can't take, with its reason below |
| set.plugins.open | Settings, Plugins, beside the state | Ghost button | Change · Details | Change where something can be changed there, else Details; no press where there is nothing to open. Opens in place, one row at a time |
| set.plugins.failed | Settings, Plugins, a failed row | Two lines | {SimBrief} stopped answering. It is off until wayPoint restarts. · Its values say can't tell; its step asks you. | The reason comes from wayPoint, then what it does meanwhile. Seen without opening the row |
| set.plugins.unread | Settings, Plugins, the plugins not read | FieldError, button | {wayPoint isn't answering.} Until the plugins are read again, their rows can't tell. · Read again | The reason alone where they were never read. After a read that failed no row keeps its state, switch or values of before: Can't tell: not read again |
| set.plugins.empty | Settings, Plugins, a list with nothing in it | Line | wayPoint has no plugins to show. | |
| set.plugins.vamsys | The vAMSYS row, opened | Field, select, lines | Your airline's site address · Copy it from the address bar. wayPoint opens it in a window of its own, where you sign in. wayPoint never sees your password. If you fly for several airlines, wayPoint lists them here once you are signed in. · Airline · {Example Air · XEXA} · Switching changes the airline in every vAMSYS window you have open. · Airline: {Example Air} · wayPoint can't read your airlines: {vAMSYS did not show its airline page.} Nothing was pressed. · Open the window · Tracker: Pegasus | The picker with two or more airlines, the plain line with one, the last with none read. Pegasus is a link to its row |
| set.plugins.simbrief | The SimBrief row, opened | Field, switch | SimBrief Pilot ID or username · The Pilot ID on SimBrief's Account Settings page, or your username. wayPoint never asks for your password. · Latest plan there: {XEXA} to {XEXB}, made {10 Jan 09:52Z}. · Use my browser instead · For a sign-in with Google, Apple, Microsoft or Facebook. SimBrief opens in your browser, and you press Generate there. | The line on the latest plan stands in the place of the help once SimBrief answered |
| set.plugins.vatsim | The VATSIM row, opened | Field, line | VATSIM ID · wayPoint reads public data for this ID. It never asks for your VATSIM password. · Client: vPilot | vPilot is a link to its row |
| set.plugins.fr24 | The Flightradar24 row, opened | Fields, lines | Flightradar24 API token · Saved, ends in {9999}. · Without a key wayPoint uses a free source, adsb.lol, which only knows the route. The token stays on this PC. · Remove · Monthly credit ceiling · Credits left this month: {1,200} of your {1,234} · Flightradar24 counts {34} credits used in the last 30 days · Flightradar24 did not accept the saved key. A new one is checked with Flightradar24 before it replaces it. The token stays on this PC. · Credits left this month: not known of your {1,234} · Credits used in the last 30 days: not read from Flightradar24 | The key never comes back to the page: the field is empty, the line says that one is saved |
| set.plugins.field | Every field in an opened row | Button, link | Save · Where do I find it? | Save is the primary only while the field is still empty |
| set.plugins.wrong | A value that will not do | FieldError | That is not a site address. Copy it from the address bar; it starts with https. · Digits only: the number you sign in to VATSIM with. · Flightradar24 did not accept this token. Nothing was saved. · Choose a whole number of credits from 0 to 100,000. | Under its own field, amber with the triangle |
| set.plugins.signin | vAMSYS, SimBrief, VATSIM, opened | Line, button | {vAMSYS} sign-in: Signed in · Not signed in · Sign-in not checked · Checking… · Can't tell while it has failed · Sign in · Check sign-in | The press only where the plugin has one and it is needed: Sign in when not signed in, Check sign-in when not checked. SimBrief has none. Can't tell while the plugin has failed: only what the pilot saved or chose stays |
| set.plugins.flows | What wayPoint does there, opened | Line with a link | Book for me in vAMSYS · Generate the plan for me · File the plan for me · Connect vPilot for me · wayPoint handles it · Flight report: {On} · see Flows · Started and closed by wayPoint: see Flows | Words, never a second switch: the switch is in Flows |
| set.plugins.phone | A setting only the PC may change, on a phone or tablet | Line | Change this on the PC. | In the place of the field and its presses. For the pilot's own aircraft profiles once, in the foot of the group: "Your own profiles are files in one folder. Change this on the PC." |
| set.plugins.aircraft | Aircraft | Lines, badge, foot | Types: {A318, A319, A320} · Reads: {flap names; parking brake from the aircraft's own switch}. · Yours · Your own profiles are files in one folder. · Open the folder · Read again | Yours marks a profile of the pilot. Only those have a switch, off until it is switched on, on the PC. What can be read: flap names · parking brake from the aircraft's own switch · autopilot from the aircraft's own switch |
| set.plugins.own | A profile of the pilot, opened | Switch, line | Use {Example XTWN} · Once switched on: the flap names count at once, the rest from the next start of the sim. No automatic step goes by it. · Once switched on: it counts from the next start of the sim. No automatic step goes by it. | The line only where the profile reads something of the sim. The badge Yours stands whatever name the file gives |
| set.plugins.notused | A file wayPoint can't take, on its row | Line | It has a field wayPoint doesn't know. · It has {atcModelEquals}, which only wayPoint's own profiles may have. · It is too large. · It is not written as a profile is. · It is a link, which wayPoint doesn't follow. · Its file name is too long or has signs wayPoint doesn't take. · It can't be read now. · It has the id of one of wayPoint's own. · It has the name of one of wayPoint's own. · Another file of yours has its id. · wayPoint reads at most 20 profiles, the first ones by name. · wayPoint looks at no more than 200 files in the folder and reads at most 20 profiles. · Its id is not valid. · Its name is not valid. · It was made for another wayPoint. · It has too many entries. · One of its types is not valid. · One of its titles is not valid. · One of its flap names is not valid. · One of its variables is not valid. · One of its readings is not valid. · One of its sources is not valid. | The row is named after the file, never after where it is; else "A file with an odd name", "{2} more files", "Many more files", "Your profiles folder". Nothing of the file's own words is shown |
| set.plugins.own.refused | Below the group, after a press that did nothing | FieldError | That file has changed since this page showed it. Nothing was switched: press Read again. · Your profiles together ask for more values than wayPoint reads from the sim. Nothing was switched. · Windows could not open the folder. · wayPoint can't save your setup. Nothing was changed. · wayPoint has no such setting there. Nothing was changed. · wayPoint didn't understand that. Nothing was changed. · Your own aircraft profiles are changed on the PC. | The last is the answer to a phone or tablet, whose page has no such press |

## 28. Tips and hints: where you are and what a step does (round 14)

Owner follow-up: "add short tips and mini descriptions, so the pilot always knows where they are and what they are doing." For the places below this overrides §1 (no help text by default): each place has its line, each step on Fly its hint, and a control whose effect is not obvious its tip. Everywhere else §1 still holds. All three are quiet: muted words, a faint "i", nothing that moves.

| Kind | Component | Length | Form | Shown |
|---|---|---|---|---|
| Place line | `wp-place__line`, under the place's name at the start of the header | 60 ch | one sentence, period | always; it is the place's title |
| Hint | `wp-hint`, one line under a step's title or above the part it is about | 80 ch | one or two short sentences, period | while Show tips is on |
| Tip | `wp-tip`, a faint "i" beside the control, opens a short popover | 160 ch, as an InfoPopover (§3) | "On: … Off: …" for a switch; otherwise what it does and what it doesn't | while Show tips is on |

A tip opens on hover with a mouse (after 500 ms, as a tooltip, §8), on tap, and with Enter or Space; Esc or a click outside closes it; a click keeps a hover-opened tip open. Its "i" has `aria-label` "About {thing}". Never two tips on one control, never a tip that repeats the hint beside it, at most one hint per step. Show tips (Settings, Look) is on at first.

| Key | Where | Component | String | Note |
|---|---|---|---|---|
| place.fly | Fly | Place line | Choose how you fly, pick the flight, press Dispatch. | SimBrief: Choose how you fly, set the route, press Dispatch. Free flight: Choose how you fly, say where from, press Dispatch. |
| place.flows | Flows | Place line | What wayPoint does for this kind of flight, in order. | |
| place.logbook | Logbook | Place line | Every flight you flew, and what they show over time. | |
| place.settings | Settings | Place line | Accounts, plugins, look, window, notifications, phone and reset. | |
| hint.fly.routes | Fly, Flown before (SimBrief, free flight) | Hint | Press one to fill in From and To. | |
| hint.fly.to | Fly, Where to (free flight) | Hint | Type the airport you fly to. Its name shows when wayPoint knows it. | |
| hint.fly.aircraft | Fly, aircraft list (airline) | Hint | Allowed on this flight. Your last one comes first. | |
| hint.fly.simAircraft | Fly, aircraft list (SimBrief, free flight) | Hint | The liveries found in your sim. | |
| hint.fly.noflight | Fly, aircraft list before a flight is picked | Hint | Pick a flight first. The aircraft allowed on it show here. | |
| hint.fly.dispatch | Fly, the bar's sub line | (fly.bar, §27) | vAMSYS opens in wayPoint's window. Your apps start once the flight is booked, planned and filed. | The sub line is the Dispatch hint; it names what this scenario does |
| hint.fly.busy | Fly, while dispatching, top of the page | Hint, `role="status"` | You can leave this screen. wayPoint keeps going and opens the flight when it is ready. | The bar's sub line says the step (fly.bar.busy) |
| tip.flows.simbrief | Flows, SimBrief line, where wayPoint makes the plan | Tip | On: wayPoint fills in SimBrief, checks the values and presses Generate Flight once. Off: you press it there. | 1.0.13 |
| tip.flows.vatsim | Flows, VATSIM line | Tip | On: when you press Dispatch, wayPoint files your plan on VATSIM. Off: wayPoint does not file, and you file on VATSIM yourself. | |
| conn.vpilot.older | Connections, vPilot, the quiet line | Text | vPilot still runs wayPoint's older plugin. ATC messages start after vPilot's next start. | 1.0.6. In place of the line on where the plugin stands |
| tip.flows.vpilot | Flows, vPilot line | Tip | On: once the sim is ready, wayPoint connects vPilot with your callsign through vPilot's plugin. Off: you press Connect in vPilot. | |
| tip.flows.pegasus | Flows, Pegasus line | Tip | On: wayPoint starts the flight in Pegasus, completes it on stand and submits the report. Off: you do these in Pegasus. | |
| tip.flows.actions | Flows, a flow's head | Tip | Account signs in to a service or changes its account. Swap picks another app for the same job; wayPoint keeps the change in your own copy of this flow. | One per flow, not one per line |
| tip.flows.apps | Flows, an app's line | Tip | Change sets when the app starts. Locate points wayPoint at an app the scan didn't find. | |
| tip.connect | Beside Connect, where a service is not connected | Tip | Connect signs wayPoint in to {SimBrief}. wayPoint keeps the sign-in on this PC and never sees your password. | |
| tip.countdown | Flight, "Off blocks in" | Tip, beside the plan time | Counts down to the plan's off blocks time. It is a plan time, not a slot: nothing happens by itself at zero. | Also for other countdowns: name what it counts to and that it is not a slot |
| tip.log.import | Logbook, beside Bring in | Tip | wayPoint reads your past sessions from VATSIM's public data for your VATSIM ID. They are marked Imported and never used for landing or fuel notes. | |
| tip.set.tablet | Settings, Phone and tablet, Open on a tablet | Tip | If you set a PIN, a tablet asks for it before it shows anything. A tablet can never take the PIN away. | |
| tip.set.pin | Settings, Phone and tablet, PIN | Tip | The PIN keeps others off wayPoint on this PC and on tablets. Only this PC can change it or take it away. | |
| set.look.tips | Settings, Appearance | Row, switch | Show tips · The small i marks and the one-line hints. The line under each place's name stays. | On at first |
| set.look.panels | Settings › Appearance | Panels over the wallpaper · How much of the picture shows through cards, lists and bars. It stops at 70 %, so text stays easy to read. | Slider, 70 to 100 % solid, 100 % at first, with a live preview |

## 29. Windows notifications (round 15)

Owner, after the design review. wayPoint shows a Windows notification only when its window is not in front; in front, the same thing is in the bar. Four kinds, each with its own switch in Settings › Notifications, all on at first. The wayPoint diamond and the name "wayPoint" head each one (Windows draws them). Title at most 40 characters, body at most 90, buttons one or two words.

| Key | When | Title | Body | Buttons | Notes |
|---|---|---|---|---|---|
| note.needs | An ask only the pilot can answer opens | wayPoint needs you | {Import the plan in the Fenix}. {Loading fuel waits for it.} | Open wayPoint | The body is the ask's title, then what waits for it. The button opens wayPoint at that ask |
| note.countdown | wayPoint starts a countdown before acting by itself | {Connecting vPilot} in {10} s | {DNV418 goes on VATSIM} unless you stop it. | Stop · Open wayPoint | Stop is the same as Stop in the bar. Gone when the countdown ends |
| note.done | The report was sent through Pegasus | Flight done · {DNV418} | Report sent through Pegasus. Landing {182} ft/min, flight time {2 h 31 min}. | Open debrief | Values as the debrief shows them; "not recorded" if not read |
| note.update | A newer wayPoint is out, no flight open, Later not pressed | wayPoint {1.0.7} is out · wayPoint {1.0.6} build {3} is out | Open wayPoint to update. Your flights and settings stay. | Open wayPoint | Once per version and build |
| note.atc | A controller writes to the pilot, names the callsign on frequency, or sends a SELCAL | {EDDF_APP} is calling you · {EDDF_APP} on {120.805} · SELCAL from {EDDF_CTR} | {The text as sent} · On {120.805}. Answer on the radio. | Open wayPoint | 1.0.6. Without a readable frequency: "is calling you", and "Answer on the radio." alone |
| note.off | The connection to VATSIM ended in flight and wayPoint did not end it | You are off VATSIM | The connection ended at {20:31}Z. wayPoint doesn't see why. Check vPilot and connect again. | Open wayPoint | 1.0.6 |
| note.atc.ahead | The next station on the route is 10 minutes or less ahead | ATC ahead in {10} min | {LOVV_CTR} · {Wien} · {134.350}. Likely: sector heights aren't known. | Open wayPoint | 1.0.6. Once per station and flight. A name too long for the line is left out |
| note.atc.left | The aircraft left an outline whose station is still online | Leaving {LOVV_CTR} | You have likely left its airspace. | Open wayPoint | 1.0.6. Once per station and flight |
| note.atc.online | A station on the rest of the route or at your airports comes online | {EDDF_APP} is online | {120.805} · on your route, likely in {25} min / on your route, you are likely in it / at {EDDF}, your arrival / departure / alternate | Open wayPoint | 1.0.6. At most one message about a station in 10 minutes |
| note.atc.offline | Such a station has been gone for 2 minutes | {EDDF_APP} went offline | It was on your route. / It was at {EDDF}, your arrival. | Open wayPoint | 1.0.6 |
| note.away.descent | Away, top of descent 10 minutes or less ahead | Top of descent in {10} min | You are away and off VATSIM. Press I'm back in wayPoint when you return. | Open wayPoint | 1.0.6. These four are told in a critical phase too, once each |
| note.away.ahead | Away, the next station 10 minutes or less ahead | ATC ahead in {10} min | {LOVV_CTR} · {134.350}. You are away and off VATSIM. | Open wayPoint | 1.0.6 |
| note.away.here | Away, a station comes online where the aircraft is, or the aircraft enters one | ATC is online where you are | {LOVV_CTR} · {134.350}. You are away and off VATSIM. | Open wayPoint | 1.0.6 |
| note.away.late | vPilot connects after Stay away, because the connect had already gone out | You are on VATSIM again | vPilot connected as {WPT101} after you chose Stay away. | Open wayPoint | 1.0.6. wayPoint files no plan for this connection by itself |
| note.away.down | Away, the aircraft descends | Your aircraft has started down | You are away and off VATSIM. | Open wayPoint | 1.0.6 |
| set.note.needs | Settings › Notifications | wayPoint needs you | Something only you can do, such as importing the plan in the Fenix. Open wayPoint goes straight to it. | switch, on | |
| set.note.countdown | Settings › Notifications | Countdown starting | Before wayPoint connects or starts something by itself. Stop is on the notification. | switch, on | |
| set.note.done | Settings › Notifications | Flight done | The report was sent through Pegasus, with the landing rate and the flight time. | switch, on | |
| set.note.updates | Settings › Notifications | Updates | A newer wayPoint is out. | switch, on | |
| set.flight.ahead | Settings › Notifications, under the group heading "In flight" | ATC ahead | About 10 minutes before a sector with ATC online, and when you leave one. | switch, on | 1.0.6 |
| set.flight.online | The same group | ATC online or offline | A station on the rest of your route or at your airports comes or goes. | switch, on | 1.0.6 |
| set.flight.messages | The same group | ATC messages me | A controller writes to you, names your callsign or sends a SELCAL. | switch, on | 1.0.6 |
| set.flight.off | The same group | Connection to VATSIM lost | The connection ended during a flight and wayPoint did not end it. | switch, on | 1.0.6 |
| set.flight.away | The same group | While I'm away | After Step away: before top of descent and before ATC. | switch, on | 1.0.6 |
| set.note.foot | Under the switches, once | | Shown only when the wayPoint window is not in front. | | |

Updates (1.0.6, build 2): wayPoint reads which version and build is the latest 60 s after it starts and then every 6 h, never by itself during a flight, and on "Check now" in Settings › About. Nothing is fetched or put in without a press. A newer version: the banner on Fly and About say "wayPoint {1.0.7} is out" · "You have {1.0.6}." with "Update and restart" (filled) and, in the banner, "Later". The same version with a newer build, a copy not installed by Setup.exe, or an update that could not be fetched: "A newer build of wayPoint {1.0.6} is out: build {3}" · "You have build {2}. Run Setup.exe from the download page. If it says wayPoint is already installed, choose Repair. Your settings and flights stay." with "Open the download page" (filled in the banner, a link in About). After a failed fetch the body starts "It could not be put in from here." Later closes the banner, the header line and the notification until the next start or a still newer one; About keeps it. The header place line says "wayPoint {1.0.7} is out" quietly on the other places. While it runs: "Getting wayPoint {1.0.7}. It closes and starts again by itself." A flight opened meanwhile holds it: "Version {1.0.7} is ready. Restart to update." with Restart. From Dispatch until the flight is done only About says it: "wayPoint {1.0.7} is out. It can wait until after the flight."; a press is refused: "wayPoint updates after the flight. Finish or cancel the flight first." About also says "This is the latest version." (only when read), "This build is newer than the published one.", after Check now without an answer "Couldn't check. Try again later.", and "Last checked {14:05}Z". A phone has no buttons for it: "wayPoint is updated on the PC."

Built in 6o. The example aircraft in set.note.needs is shown as "your aircraft" in the app (the help is generic, the aircraft is not known in Settings). Stop on note.countdown reaches the core exactly as Stop in the bar: the round it names ends and nothing is sent; a Stop for a round already over does nothing. A press on note.needs or note.countdown brings the window forward at the flight; Open debrief opens that flight's debrief. None is shown while a wayPoint window is in front, and one not shown then is not shown later. The flight's alerts (ATC, off VATSIM, away) are then a toast with their title on every page; on the PIN lock screen the page says nothing of them, so there the notification is shown although the window is in front, for messages only their number. At most 40 characters in the title and 90 in the body: longer is cut at a word with "…", the ask's second sentence first.

**In flight (1.0.6).** An alert of the group "In flight" is a Windows notification with the one button Open wayPoint, and at the same moment a toast on an open flight page: its title alone, 4 s. Each is told once. In a critical phase it waits and is told afterwards if it is still true; those of "While I'm away" don't wait. It goes when it is no longer true. With several at once the order is message, off VATSIM, away, ATC. Nothing from before wayPoint's start is told.

Locked, a message from ATC is only counted: "1 message is waiting" ("{3} messages are waiting") with "Unlock wayPoint to read it.", and the same count under the PIN field. No sender and no text.

## 30. Fly while Dispatch runs (1.0.4)

The sentences and button words are the asks' own (§23, §26). Only these are the ticket's.

| Where | Words |
|---|---|
| A step's word | Needs you · Differs · Skipped · Until {10:20}Z · {3} of {5} running · Waiting for the {filing} · {MSFS 2024} is not running · {vPilot} didn't start · Can't tell if {vPilot} runs · Checking what runs · {3} running, {2} closed by you · MSFS not ready · MSFS closed |
| A step at work with no ask | wayPoint is filing your plan on VATSIM. Nothing to press. |
| At the limit | wayPoint files by itself at {10:20}Z. It has asked myVATSIM as often as it may for now. |
| The other presses | Other ways: Show the values to copy · File it myself · Skip filing |
| A countdown | Stop the countdown (the flight's own Stop stands at the foot) |
| Start, before its time | Your apps start in this order once the flight is {booked, planned and filed}. |
| One app failed, while others start | {vPilot} didn't start. |
| An app's file changed | {Volanta} changed. Answer its notice. |
| Where the values are from | From your plan, read {09:52}Z. · Read the plan again |
| Beside Stop | Ends the flight here. Your booking stays on vAMSYS. · Charts |
| All through | Dispatched · Every step is done. |
