# wayPoint EFB design system

Mentions of product-spec, integrations, owner statements and work orders point to planning notes that are not part of this repository.

## Files

| File | What it is |
|---|---|
| `tokens.css` | Primitives (`--p-*`), semantic tokens for both themes, density and layout widths. The only place raw values live. |
| `components.css` | Every `wp-` component, in `@layer components`; swaps for breakpoint and touch in `@layer utilities`. |
| `flight.css`, `insights.css` | The flight screen of 1.0.9 (prefix `ol-`, the open leg) and Insights of 1.0.9 (prefix `ix-`). Outside the layers, loaded after the app's own styles. Semantic tokens only. |
| `icons.js` | Injects one inline SVG sprite (`#i-*`). No network. `window.wpIcons` lists the names. Includes the nine stage pictograms (`i-stage-*`). Since round 12 also the 18 outline app icons (`#app-*`, `window.wpAppIcons`) and the wayPoint mark (`#wp-mark`). |
| `brand/` | The wayPoint mark (round 12): `mark.svg`, a solid faceted blue diamond with the centre dot cut out (four faces, light from the top left, hole radius 30 of 256); `make.ps1` draws the PNGs and the Windows `.ico` from the same geometry (hole radius 40 of 256 at 24 px and below, so it stays open); `mark-16.png` to `mark-256.png`. The only coloured, filled drawing in the system: never tinted, outlined, recoloured or used as a status. In pages: `<svg class="wp-mark"><use href="#wp-mark"/></svg>`. |
| `app-icons/` | The outline app icons (statement 53, spec 6.9): 24 grid, stroke 1.5, round caps, like the rail's icons. `tools/app-icons.mjs` writes them into `icons.js`; draw them in a `wp-icon-tile` with the app's tint. |
| `wallpapers/` | The six wallpapers (spec 6.8), dark and quiet so a tint can sit over them; `make.mjs` draws them, `preview.html` shows them. The thumbnails in Settings are the same files, scaled. |
| `tools/nav-rail.mjs` | Rewrites every nav rail in the screens and the gallery to the four places of round 12 and puts the mark in its tile. |
| `tools/app-icons.mjs` | Writes the app-icon block of `icons.js` from `app-icons/*.svg`. |
| `skylines.js` | Injects the five city skylines as symbols (`#sky-sofia`, `#sky-frankfurt`, `#sky-cologne`, `#sky-athens`, `#sky-airfield`), painted from `--color-skyline-*`. `window.wpSkylines` lists them. |
| `gallery.html` | Every component in every state. Appearance and density switch at the top, or `?theme=light\|dark&density=touch`. Its scripts are `gallery-boot.js` (theme and density before first paint) and `gallery.js` (the switches, the live contrast table, the icon list); no inline script anywhere. |
| `screens/_template.html` | Start here for a screen: the full app shell with sample data. `?theme=`, `?density=touch`, `?frame=1\|2\|3\|4` (Prepare mismatch · Cruise · tablet Flight record sheet after a go-around · sim silent; the flight screen itself is `05-in-flight.html`). Its header comment holds the canonical flight data. |
| `screens/01-onboarding.html` to `screens/12-insights.html` | The screens, each a column of numbered frames (`?frame=n`). Local `<style>` holds only the review-frame chrome; everything else is in `components.css`. `13-fly.html` is the first screen (Fly, round 12). `04-prepare.html` is the Prepare stage of the example evening in time order, from Start to pushback, with every ask drawn at the moment it is raised; `05-in-flight.html` continues it. Retired in round 6: `07-home.html` (replaced by 08) and `09-asks.html` (its asks moved into 04). Redrawn in round 8: `01-onboarding.html` (first run, A6), `03-flow-editor.html` (the flow editor, A9) and `06-crash-resume.html` (the side paths, C11 to C14: sim crash and resume, wayPoint restarted, runway change, go-around, diversion, return to stand, away mode, pause, Free flight in flight). No frame tells the old story any more. |
| `screens/screens.js` | The shared behaviour of the screens, declared in markup: popovers, menus, sheets and dialogs, tabs, radios, checkboxes, links between screens (`data-goto`), Appearance (`data-theme-set`, which also shows the active theme as checked), Copy (`data-copy`, with a "Copied" toast), `?theme`, `?density`, `?frame`. The attribute list is at its top. |
| `content-guide.md` | Words: which help component, status words, time and units, the copy inventory. |
| `tools/check-tokens.mjs` | Contrast and theme-parity checker for `tokens.css`. |
| `tools/profile-strip.mjs` | Writes the profile strip (`wp-profile`) markup for a state and a time of the example flight; `--debrief` writes the larger strip of the debrief. |
| `tools/force-states.mjs` | Writes `gallery-states.css`: a copy of every hover, pressed and focus rule of `components.css` as a class (`.g-hover`, `.g-pressed`, `.g-focus`), for the gallery's state grid. Run it after changing a state rule. |
| `gallery-states.css` | Written by the tool above. Gallery only; no screen loads it. |
| `screens/11-debrief.html` | The debrief (C8): header and times strip, the two scores with their parts, coaching notes, touchdown card, approach ribbon, the flown profile over the plan, fuel by phase (wayPoint doesn't read fuel yet), Done. Drawn as five stacked viewports, then the first flight ever, a go-around with a firm landing in a gusty crosswind, and the tablet. |
| `screens/12-insights.html` | Insights (E1 to E6): Home, You, Aircraft, Airports and routes, Your evenings, Logbook, and the states after one flight, before the first flight and seeded from VATSIM history. |
| `screens/17-flight.html` | The flight screen of 1.0.9, 51 frames: the band of six gates with the open leg, the boarding pass until off blocks, the instruments, the weather card, the ask card, the menus, Dispatch's five steps; 34 to 38 the off-block time in its tones (1.0.12); 39 the real flight line; 40 the weather box in full (1.0.11); 41 to 45 flaps, autopilot and Mach, 2, 3 and 46 to 49 the loading in numbers, 6, 7, 43, 50 and 51 the weather of the sector being flown (1.0.12). Takes the place of the strip, the bar and the now band of 04 and 05. |
| `screens/18-insights.html` | Insights of 1.0.9: the home page and "Approach, in depth". Takes the place of the home frames of 12. |
| `screens/13-fly.html` to `screens/16-settings.html` | Round 12, the new organisation: Fly (redrawn in 1.0.2, 17 frames), Flows (10), Logbook (4), Settings (17). `screens/13-organisation/` holds the owner's target pictures they are checked against. |
| `archive/` | Superseded: the round 1 explorations, the round 2 review, the old first-run wizard notes. Kept for the record; nothing there is current. |

## Rules (the merged direction)

0. Fly while Dispatch runs is the exception to rules 2, 5 and 16: the ask, its one filled button and its tile are in the open step of the ticket, and the header has no place line. See "Added in 1.0.4". Round 12 overrides rules 1 and 2 where they differ: the rail has four places (Fly, Flows, Logbook, Settings) and the action bar sits under the header, not at the foot. See "Added in round 12".
1. App shell (`wp-app--strip`, round 4): nav rail with visible labels (Home, which opens Start, Flight, Flows, Logbook, Insights, Connections, Settings; Logbook opens the Logbook page of Insights; sim state at its foot; 88 px wide since round 6) · flight header (route as two airports with their names, callsign, aircraft, network, the tool strip, exception count, UTC clock) · profile strip · board (main track and an aside) · fixed action bar. No right column: the tool list opens as a sheet from the strip.
2. The action bar holds one ask, or one quiet line, and at most one primary. Primaries live nowhere else on Flight screens.
   - Who does a step (round 11, spec 4.6): by default wayPoint does it and reports it (progress, then a toast with the wayPoint mark). Where a page can be filled in but the press is the pilot's, the ask is a one-press ask: its line starts with "One press." and its primary opens the filled-in page (Generate the plan). Since statement 58 wayPoint files on VATSIM, connects and disconnects through vPilot's plugin and starts the flight in Pegasus itself; those asks exist only as fallbacks. A plain ask remains only where the tool gives no way, and it says why in one quiet line (`wp-ask__remind`).
   - An ask (`wp-ask`) when the next thing only the pilot can do happens in the window of another tool: the tool tile, the action, the reason, and "Open {tool}" as the primary. One at a time; later asks wait in a queue ("2 more later", `wp-ask-queue`) and as a hand on their stage-line stop (`wp-stage-line__ask`).
   - Two closings, visibly different: wayPoint can see the result (eye, "wayPoint will see it"; no Done; it closes by itself with a short toast that says what wayPoint saw), or it cannot (struck eye, "wayPoint can't see this"; a Done button).
   - Calm by default (no colour on the bar). Amber (`data-tone="warning"`) only when the moment is about to pass; today only one: parking brake released with Pegasus tracking not confirmed.
   - The buttons of an ask (the owner, 19 Dec): all `wp-button--lg` and one width. One is filled at most, the last: the thing to do now, named by what it does ("Do the security check", "Look at the form", "File it myself"), never "window" or "site"; this overrides "Open {tool}" above. While wayPoint works none is, and the line ends "Nothing to press."
   - A skip is always there and says what it leaves out ("Skip filing", "Skip booking", "Skip the plan", else "Not this time"); the Flight record keeps the skipped ask under its stage, dashed, with the time.
   - A quiet line (icon and words, no ask) when the next thing happens inside the sim (push back, unpause), while wayPoint does a step itself ("wayPoint is loading XA-DNA at LBSF") or when the thing is wayPoint's own choice (Retry, Resume); the bar names the thing and any primary is wayPoint's.
   - "Recheck now" is never primary.
   - While a sheet or dialog is open, the action bar is inert (`inert` on it, or a `wp-dialog-backdrop` in or after `wp-app`) and its primary is drawn as a secondary.
3. Flight screens (round 5, spec 7.1 and 7.3): the profile strip (`wp-profile`) under the header, across main and the rack. Left cap: the departure skyline with its ICAO code and real name; right cap: the arrival skyline. Between them the planned vertical profile is an outline; the flown part is a line with a soft fill; one side-view aircraft sits at the real time and height and pitches with the stage. Six markers (off blocks, take-off, top of climb, top of descent, landing, on blocks) are hollow while planned and filled once they happened, with the time and the difference in words. Stage names sit under their part of the line. "Next: waypoint, distance, minutes" stands beside the aircraft. No ticks, no looping animation. Its button opens the Flight record sheet, the only place the vertical `wp-stage-rail` remains. Launcher sub-steps stay in the Prepare screen.
   - States: before the plan (a ground line and the two caps), plan picked up (outline only), each stage, go-around (a bump at the arrival end with its time; nothing already flown is redrawn), diversion (the planned destination greys on the horizon, the line bends to a third cap with its own skyline), gap (hatched, never drawn as flown), sim silent (the aircraft greys where it was last seen), no plan (no outline, no arrival cap, the way ahead dotted). The axis is time, linear, from planned off blocks to on blocks; when the landing estimate moves, the scale moves with it. The exact order of every pass lives in the Flight record, where a repeat is named "Approach · 2nd".
   - Reading it: hover, tap or the arrow keys on the chart read time, height and planned fuel at that point; a tap on a marker reads planned against actual; the airport names on the caps open the airport facts. Nothing depends on hover alone.
   - How it is drawn: one SVG placed in percent (no viewBox on the outer element), so it stretches to any width and its text stays upright. `tools/profile-strip.mjs` writes the markup from the example flight: `node tools/profile-strip.mjs <state> [HH:MM] [id] [--compact]`, states `empty | plan | flight | silent | gap | open-gap | go-around | diversion | no-plan`. Paste its output where `wp-app__line` goes.
4. Main column. On the flight screen (05): a Now band (`wp-now-band`) of four or five large live values chosen per stage (`wp-vital`, the first is the lead), each with one comparison against the plan in words, then a quiet secondary list (`dl.wp-also`, not on the tablet); the aside is the Ahead column (`wp-ahead`: the next thing first) and the arrival city card with the destination's weather. No equal grid of tiles, no sentence as the hero. Source and age are not printed under a value: the value is a button and a tap opens "How measured" (`wp-popover wp-measure`: source, age, method, and the limit said once). A value is flagged in place only when it is not live: "plan" (the tool can't be read, the plan value stands in; never a live figure, never a match), "Stale, 6 min", or what is missing ("Not recorded", "VATSIM not read"). Elsewhere (Prepare, recovery): the Now card, the one thing that matters now (`--compact` when a table follows). The only derived values are arithmetic on shown, sourced values, and "How measured" names the basis ("Computed by wayPoint on the plan route").
5. Tools (round 5, spec 6.1): a `wp-tool-strip` in the header. While every tool of the flow runs it is one dot and the word "Tools" (a hollow dot while some have not started yet). A tile appears only for a tool that needs attention: the subject of the current ask keeps a small tile with a corner badge; a tool with a problem steps forward with its name and one line, led by its status icon (never colour alone). Pressing the strip opens the full list as a sheet, in flow order, one state word each, with the flight recorder at its foot. Start times, sources and ages are not in the list. The optional vAMSYS sign-in is not a tool and never sits in the strip or the list.
   - Why the header and not a right edge: the header is already the state row (network, exception count, clock), it costs the content no width, and it is the same at 1280 and on the tablet, so the tablet's summary row goes away. A rail on the right would still take a column, and a stepped-forward name and line would not fit in it.
   - Count rule: m is the owned tools that are set up; n is those that are ok now. The vAMSYS sign-in is optional and is not in the list at all: it appears only on the Connections page, as its own row with three states since round 10 (Signed in · Not enabled by your airline yet · Not signed in); never counted, never worded as missing or not connected, never an error (spec 4.5 and 6.4).
   - Stale rule: rows whose data comes from the sim go stale (grey, clock icon, age, "Stale") while the sim is paused or silent. Never a green tick on old data. The nav-rail foot says Paused or No data.
   - Not connected: grey state and plug, the tool name in full text colour; never counted as a problem.
   - Header network badge is a state: On VATSIM · Not on VATSIM · Offline flight · VATSIM · not read.
6. Readiness: the compare matrix on desktop (check with its icon · plan · aircraft or tool · difference in words · status). Only exceptions are tinted. Not connected is neutral and not counted. On the tablet, matching checks fold to "4 checks match · Show".
7. At 1100 px wide or less, the profile strip is 96 px high and keeps words only for the current stage and the next marker; the Now band shows four values, two by two, and the secondary list is hidden (the tablet is the glanceable view: strip, four large values, Ahead); the board's aside narrows to 280; when a tool steps forward the callsign leaves the header, so the tool's name and line fit.
   - Sheets are dialogs: `role="dialog"`, `aria-modal="true"`, `aria-labelledby` pointing at the sheet title, and a Close button.
   - Focus rule: opening a sheet moves focus to its title or first control and keeps it inside the sheet; Esc, Close or a tap on the scrim closes it and returns focus to whatever opened it. `screens.js` does all of this from `data-opens` and `data-closes`. Everything behind it, the action bar included, is inert.
8. Colour: violet = needs you · amber = doesn't match, and a field problem the pilot can fix · red = failed launcher step ("Didn't start") or script ("Failed") and nothing else · grey = not connected, idle, stale, paused, not known, in progress (starting, checking: static loader icon, never the accent), in another tool, a service that didn't answer · green = ok · accent = what you can press. Status is never colour alone; "can't tell" uses the question mark, not the plug.
9. Launcher: a needs-you step doesn't hold up later steps unless one is set to wait for it. "Waits for" names the step ("waits for Connect to VATSIM"), never its number. A failed step pauses the run and offers Retry and Skip step.
10. "Recheck now" is a ghost button beside the check summary. Times are written 19:40Z, never with seconds.
11. Size: main actions (the action-bar primary, `--lg`) are 40 px on desktop and 48 px on touch (`?density=touch`, `--hit-main`). On the desktop, with a mouse, 40 px keeps the bar compact; the touch density keeps 48 px where fingers are used. design-flows rule 13 says the same since its draft 2.
12. Terms: an abbreviation or term explained once per screen is a `wp-term` (dotted underline) that opens an InfoPopover on click or tap. Never hover-only.
13. Words: no en dash, em dash or minus sign anywhere, in copy, samples or comments. Routes "LBSF to EDDF", ranges "20:47Z to 20:49Z", differences in words ("6,300 kg under the plan"), an empty cell "None" or empty. See content-guide §13 to §20.
14. Interaction: every pressable thing has hover, pressed and focus, plus selected and disabled where they apply. Nothing depends on hover. Cards that open something lift slightly (transform only, `--duration-fast`); nothing loops.
15. Rows line up (round 13). In one list, an icon, a name, a value, a state, a switch or a button stands at the same x in every row, whatever the row holds; a missing item leaves its column empty and nothing slides over. A row's end that holds a state, a switch or an action is a trail of three fixed columns, state (right-aligned) | switch | action (`--width-trail-*`). A row with only buttons ends them at the row's end. Grid columns of rows never grow with their content (`minmax(0, …)`), and rows of one list share their columns (fixed widths, or `subgrid`). See "Added in round 13".
16. Where you are, what a step does (round 14). The header starts with the place's name and one line on what it is for (`wp-place`). Each step on Fly has a one-line hint (`wp-hint`), and a control whose effect is not obvious has a tip (`wp-tip`): a faint "i" that opens a short popover on hover with a mouse, on tap and with Enter or Space. All quiet; Show tips in Settings, Appearance hides hints and tips (on at first); the place line stays. Strings: content-guide §28. See "Added in round 14".

## Added in round 14

Owner follow-up: "add short tips and mini descriptions, so the pilot always knows where they are and what they are doing." Strings: content-guide §28 (it overrides §1 for these places). Gallery: "Tips and hints".

- **Place** (`p.wp-place` > `__name` + `__line`): the first thing in the header on Fly, Flows, Logbook and Settings. The date moved under the clock (`wp-clock__date`, "21:04 local · Mon 14 Dec"). Always shown.
- **Hint** (`p.wp-hint`): one muted line, label size, no icon. On Fly under each list's title (flights, aircraft, Where to), above the summary line, and at the top of the page while dispatching (`role="status"`). The bar's sub line stays the Dispatch hint: it names what this scenario does.
- **Tip** (`span.wp-anchor.wp-tip` > `button.wp-info-trigger.wp-tip__trigger` + `span.wp-popover.wp-tip__body`): a 16 px faint "i" (`--size-tip`, `--color-tip-trigger`; its hit area is still `--hit-min`) and a popover at most `--width-tip` wide. Opens on hover after `--delay-tip` (500 ms, as a tooltip), on tap, and with Enter or Space; leaving closes a tip the mouse opened; a click keeps it. On Flows: the three take-over lines (VATSIM, vPilot, Pegasus), Account and Swap in each flow's head, Change and Locate in Your apps. Logbook: Bring in VATSIM history. Settings: the tablet and the PIN. Flight (04): the countdown to off blocks.
- **Show tips** (Settings, Appearance; a switch with `data-tips-switch`, on at first): off sets `data-tips="off"` on the root and every `.wp-tip` and `.wp-hint` hides. `?tips=off` does the same in the screens.
- **Tokens** added: `--size-tip`, `--width-tip`, `--delay-tip` (with `--p-duration-500`; a wait, not a motion), `--color-tip-trigger` (the faint text colour; an icon, so 3:1 is enough).
- Screens 13 to 16 are written by a generator kept outside the repository; their markup changed only by the place, the hints and the tips.

## Added in round 13

Owner follow-up: "align the text, icons and controls everywhere, so rows never end up ragged." The case shown: in a Flows line the state words, the switch and the button landed at different x from row to row. dev fixed it in `src/web/src/app.css` with three fixed columns (8rem, 3.5rem, 6rem); the design system now has the same rule. Every screen and the gallery were measured in headless Edge (each row part's left and right edge, per list) at 1280 and 1024 wide, and fixed until no list had a part that moved on both edges. Gallery: "Rows line up".

- **Trail** (`.wp-trail`, or a `.wp-list-row__trail` that holds a state, a switch or a button): `.wp-trail__state` (or any `[data-status]` child) in column 1, right-aligned; `.wp-switch` in column 2; `.wp-button`, `.wp-link-text` or a link in column 3, right-aligned. Tokens `--width-trail-state` 128, `--width-trail-switch` 56, `--width-trail-action` 96.
- **Flow line**: `__state` right-aligned in the state column; `__action` is the switch and button columns, so a line without a switch keeps that column empty. Replaces `--width-flow-line-state` and `--width-flow-line-action`.
- **Pick list** (Fly): the rows share one grid through `subgrid`, so time, types and block time stand in columns.
- **Logbook**: its columns are `minmax(0, n fr)`, so a long cell no longer shifts the others, and the header stands over its values. A route in a row has a fixed departure width (`--width-route-airport`; `.wp-route--fixed` elsewhere), so the leg and the arrival stand at one x.
- **List row**: when one row of a list has a lead icon, every row keeps the lead slot (an empty lead stays blank); when one row is interactive, every row takes its side padding.
- **Ahead list**: the icon column is one width (`--icon-size-lg`), so the next thing's larger icon no longer moves its text.
- **Compare row**: each value has a least width (`--width-compare-cell`). **Flow card actions** (02): the last slot has a fixed width (`--width-card-action`), so Every step stands at one place whether the other button is Edit or Make your own.
- **Kept as they are**: settings rows (one control each, ending at the card's right edge); status and launcher rows whose only trail is buttons (Retry and Skip end at the row's end); a menu's action item after its separator (its own group).

## Added in round 12

Owner, statements 53 to 58: "The current styling is good, just the organisation is not." "Having controls down there is tricky." "Apps connections should be in flow." "Nobody has to approve anything." Colours, type, spacing and the dark theme are unchanged. Target pictures: `screens/13-organisation/1-fly.png`, `2-fly-working.png`, `3-flows.png`. Strings: content-guide §27. Gallery: "The new organisation".

- **Four places on the rail**, in this order: Fly (`i-flight`), Flows (`i-flows`), Logbook (`i-logbook`), Settings (`i-settings`). Home and Start became Fly; Flight is what Fly shows after Dispatch; Connections moved into Flows; Insights became tabs of Logbook. Every rail in screens 01 to 12 and the gallery was rewritten by `tools/nav-rail.mjs` (the old current place maps to its new one). The rail's tile holds the wayPoint mark.
- **One action bar, under the header.** The shell's grid is header, bar, profile strip, banner, main; the tool rack still runs down the right on `--side`. The bar has a bottom border now. Nothing is placed at the foot of the screen; toasts keep the bottom corner. This moves the bar on every existing screen at once; their contents are unchanged. Page form `.wp-action-bar--page`: accent tile (`wp-icon-tile[data-tint="accent"]`), `__head` with `__title` and `__sub`, at most one primary. `__later` is the "5 more later" count on a flight.
- **Fly** (round 12; replaced in 1.0.2, see "Added in 1.0.2" below): `wp-toolbar` with two `wp-segmented` (source: Airline · SimBrief · Free flight; network: VATSIM · Offline; the pair is the scenario), then `wp-fly`: two `wp-pick-list` cards (flights from vAMSYS or SimBrief; aircraft by registration and type allowed on that flight; a held aircraft stays listed, `aria-disabled`, with its reason), then `wp-summary` (one line of values and Change). Dispatch is the bar's one primary; busy, its sub line says what wayPoint is doing. After Dispatch the flight is drawn in 04 and 05 as before.
- **Flows** (`14-flows.html`): one flow at a time, chosen by the same toolbar. `wp-flow-lines`: head (name, Scenario badge, last flown, Every step, Make your own) and one `wp-flow-line` per app or service: number, outline icon in its tint, name, who does what, state (the word; an icon only when something is missing), Account or Swap. Filing on VATSIM, the vPilot connect and Pegasus handling each have a `wp-switch`, on by default; off, the line gets `data-off` and says what the pilot does instead. 1.0.12, as built (frames 4 to 7): `wp-flow-steps--lines`; an app's own controls open on its line (`wp-flow-step__toggle`, `wp-flow-step__panel`), why it stayed open stands there too (`wp-flow-step__left`), the two main switches stand at the foot (`wp-flow-mains`), and Add an app, the bar's action, is a dialog that only adds.
- **Logbook** (`15-logbook.html`): every flight plus the Insights tabs; the VATSIM history import is in the bar (Bring in VATSIM history, primary only before the first flight). Content as 12-insights.
- **Settings** (`16-settings.html`): side tabs Appearance, Window, Notifications, Phone and tablet, and Reset apart (see "Added after round 16"); `wp-settings-group` of `wp-setting` rows. Appearance: the theme, wallpaper thumbnails (`wp-wallpaper-picks`, None, the six, the pilot's own, Add), tint colour and strength, Plain background in flight. A wallpaper behind a screen is `.wp-app__wallpaper` (image and tint) as the first child of `.wp-app`; cards and bars stay solid.
- **App icons**: the 18 drawings of `app-icons/` as `#app-*`, always in a tinted tile (tints as for the tools, any other app slate).
- **Tokens** added: `--width-pick-time`, `--width-flow-line-name`, `--width-flow-line-state` and `--width-flow-line-action` (both replaced in round 13 by `--width-trail-*`), `--width-wallpaper-thumb`, `--size-mark-xl`. Icons added: `i-swap`, `i-image`, `i-window`, `i-power`.
- **Archived (round 14)**: `08-start.html` (by 13), `02-flows-launcher.html` and `10-connections.html` (by 14) moved to `archive/screens-superseded/`; do not build from them. Links that led there now go to 13 and 14. Still superseded but kept: the Home and Logbook frames of `12-insights.html` (by 15). Their strings that say the pilot presses Submit on VATSIM, connects vPilot or starts the flight in Pegasus are replaced by content-guide §27.

## Added in round 11

Owner, statement 34; spec 4.6 (who does each step and how it shows). Strings: content-guide §23 (the one list of ask strings) and §26.

**wayPoint does the step; the pilot is asked only where the tool gives no way.** Three kinds, in these words everywhere: wayPoint does it · One press · Asks you.
- `04-prepare.html`, 37 frames: 1 to 14 as before, with new words (3 Generate the plan, 7 wayPoint files on VATSIM; 10 to 14 no load ask in the bar) · 15 wayPoint loads the aircraft, "Loading XA-DNA at LBSF" · 16 loaded, by wayPoint (toast, check matches) · 17 fallback: the sim did not take it, the ask "Load the Fenix at LBSF" · 18 aircraft at another airport · 19 wayPoint starts the flight in Pegasus · 20 fallback: Pegasus did not answer, escalated · 21 and 22 import (ask, with why) · 23 fuel and boarding · 24 briefing, then wayPoint connects · 25 no ATIS · 26 Connected as DNV418 · 27 fallback: wayPoint could not connect, callsign and type to copy · 28 the briefing on the tablet · 29 ready · 30 the queue · 31 the Flight record · 32 and 33 SimBrief and VATSIM · 34 vAMSYS offline · 35 SimBrief offline · 36 Free flight · 37 the pilot's own flow. Old frames 16 to 35 moved by two, except old 24 (now 27) and old 25 (now 26).
- One-press ask: `b.wp-ask__once` ("One press.") starts the ask line; filled-in values are `wp-ask__fact`, not Copy buttons. The standing setting beside Connect now is `span.wp-ask__auto` (a `wp-switch`, off, and its words "Always connect for me after the briefing").
- wayPoint loading the aircraft reuses `section.wp-loading` (two items: Loading XA-DNA at LBSF, and the check) in three states: Handed to the sim, At LBSF, Not loaded.
- A step wayPoint did itself is never written as an ask. Queue: `li.wp-ask-queue__item[data-by="waypoint"]`, the wayPoint mark and "wayPoint did it {time}" (later: "wayPoint does it") in the accent colour; the popover is titled "Asks and steps in this flight". Flight record: `li.wp-stage--ask[data-ask="waypoint"]`, "wayPoint · Loaded XA-DNA at LBSF", "Done by wayPoint {time}".
- Flows (`02-flows-launcher.html`): a tool row reads `wp-verb[data-verb="does|press|asks"]` (Does · One press · Asks you) and, where the tool gives no way, `p.wp-tool-chain__gap` under it ("wayPoint can't press this for you: the Fenix has no way in."). The legend has the same three. Every step keeps the step kinds and marks the 4.6 steps with Does and One press.
- Start (`08-start.html`): each card's one line says who does what ("wayPoint books, starts, loads and connects; you confirm."). It never claims the Fenix import or Pegasus, and it claims the booking only while "Book for me in vAMSYS" is on.
- Debrief (`11-debrief.html`): the bar says wayPoint is taking the callsign off VATSIM (statement 58: no Disconnect button); Done stays the one primary. `06-crash-resume.html` frame 4: after a resume wayPoint puts the callsign back on VATSIM itself (statement 58).
- Not changed: the flow editor (`03`) still lists "Make the plan in SimBrief" and "Load the aircraft at your departure" as Asks steps of the copied flow.

## Added in round 10

Owner, statements 31 to 33; spec 2 (glossary), 4.5, 6.2 to 6.4. Gallery: "Scenarios, flows, booking", "Scenario cards and the To slot", "First run, Flows, the editor". Strings: content-guide §26.

**Scenario is not flow.** The pilot picks a **scenario**: the kind of flight (vAMSYS online on VATSIM, vAMSYS offline, SimBrief and VATSIM, SimBrief offline, Free flight). A **flow** is the tools behind a scenario and the order wayPoint works them in. Every screen, the gallery and the content guide now use the two words this way; the nav rail label stays "Flows" and class names keep `flow` (`wp-flow-pick` is a scenario card).
- Start (`08-start.html`): "What are you flying tonight?". Each card keeps its tool icons, now outside the choose button in `div.wp-flow-pick__behind` ("The tools behind it", `__behind-label`) with `a.wp-flow-pick__flow`, "See its flow", to the Flows page. A vAMSYS card says how the booking happens in `span.wp-flow-pick__mode`: "Books inside wayPoint" or "Opens your airline's booking page" (frame 8).
- First run (`01-onboarding.html`): "Which scenarios will you fly?", then only what the tools behind them need.
- Flows (`02-flows-launcher.html`): "the tools behind each scenario". One `article.wp-flow-item` per scenario; inside it `ol.wp-tool-chain` > `li.wp-tool-chain__row` (`__order`, tile, `__tool` with the part it plays in `small`, `__does` holding a `wp-step-line` of wayPoint's verbs, `__adjust`). Adjust holds Swap (a menu button with `wp-menu--wide`, `role="menuitemradio"`) where a tool can be swapped (weather tool, network client, loader), a `wp-switch` where it can be left out, `span.wp-tool-chain__can` words on the read-only tablet. `data-off` on a row, or its switch set off, greys the row and strikes its line. `div.wp-flow-variant` is the pilot's own flow, under the scenario it belongs to, showing only what differs. Every step opens the full list in a sheet; Make your own opens a copy in the editor. Frames: 1 page, 2 every step, 3 scrolled to the own flow, 4 tablet, 5 Swap open.
- Editor (`03-flow-editor.html`): the line beside the name says which scenario the flow supports (`wp-flow-name__from`).

**Booking inside wayPoint (spec 4.5).** Two modes. Where the airline's owner has enabled wayPoint and the pilot has signed in, the first ask is "Choose your aircraft and book", inside wayPoint; otherwise wayPoint opens the airline's booking page as before. wayPoint places a booking for the signed-in pilot only; it never cancels a booking and never files a report.
- `04-prepare.html` (35 frames in round 10; 37 since round 11, see above): 1 just after Start where the airline has not enabled it (mode 2, with one quiet line and a note to copy) · 2 the booking sheet · 3 booked, next ask Make the plan · 4 vAMSYS refused · 5 route never flown · 6 the note for the airline's staff · 7 to 29 the evening as before (old 2 to 24) · 30 and 31 SimBrief and VATSIM · 32 vAMSYS offline · 33 SimBrief offline · 34 Free flight · 35 the pilot's own flow.
- `div.wp-booking` in a `wp-dialog--wide`: `__part`, `h3.wp-booking__label` (with `small` for where a list comes from), `dl.wp-booking__facts`, `.wp-booking__time`, `p.wp-booking__none` (route not found). `div.wp-aircraft-picks[role="radiogroup"]` > `button.wp-aircraft-pick[role="radio"]` (`__art`, `__text`, `__reg`, `__type`, `__note`, `__mark`): checked is an accent border and a filled mark with a tick. The aircraft are the pilot's own earlier bookings and favourites; vAMSYS gives no fleet or route list, and the sheet says so. A refusal is the existing amber `wp-callout` with vAMSYS's own words; never red.
- `button.wp-linkbutton`: a button that reads as a link inside a quiet line. `div.wp-note-text`: a short text to copy (Copy note, `data-copy="#id"`).
- Connections (`10-connections.html`): the vAMSYS sign-in row, `li.wp-conn.wp-conn--wide-action` with `p.wp-conn__more`. Frames 1 to 4 Signed in · 5 Not enabled by your airline yet (quiet, the note to copy) · 6 Not signed in, and signing in in the browser on vAMSYS's own page (`data-status="waiting"` look in the line that appears). Never an error.
- First run, frames 6 and 7: the optional, uncounted "Sign in to vAMSYS" after the identifiers, only when a vAMSYS scenario was picked (`wp-setup-id` with buttons in place of a field); frame 7 is the airline that has not enabled it. Later frames moved by two (loaders 8, look 9, done 10 and 11, tablet 12).
- Tokens: `--width-tool-chain-name`, `--width-aircraft-art`.

## Added in round 8

Spec 3, 4.4, 6.2 to 6.4, 7.4; work-order items A6, A8, A9, C11 to C14, D2, D3. Gallery: "First run, Flows, the editor", "Flow editor rows", "Wizard".

**First run** (screens/01). Short and warm: Welcome, then four counted steps (Your scenarios, Found on this PC, Your identifiers, Look and units; "Your flows" until round 10), then Done. A fifth step, Who loads fuel and boards, appears only when two or more loaders are found. Identifiers are asked here and nowhere else (owner, statement 28); each can be skipped, and what follows is said in words. Never a password.
- `wp-wizard__column--wide`, `wp-wizard__actions-inner--wide` (760 px), `wp-wizard__note`.
- `div.wp-flow-checks` > `button.wp-flow-check[role="checkbox"]`: a built-in flow as a card to tick.
- `div.wp-setup-ids` > `section.wp-setup-id[data-state="saved|skipped"]` (`__main`, `__name`, `__for`, `__where`, `__field`, `__label`, `__state`, `__skipped`): one identifier with what it adds, where to find it, the field and Skip.

**Flows page** (screens/02). The built-in flows and the pilot's own, each readable at a glance. It never starts a flight: Start lives on Home. `a.wp-link` is a link inside a sentence.
- `wp-verb[data-verb="starts|opens|asks|checks|waits"]`: the kind of a step as wayPoint's verb with its icon; only Asks is violet. `ul.wp-verbs` is the legend.
- `ol.wp-step-line` > `li.wp-step-line__seg`: a flow as one row; neighbouring steps of the same kind share a verb.
- `div.wp-flow-list` > `article.wp-flow-item[data-kind="own"]` (`__head`, `__name`, `__flown`, `__actions`, `__uses`; `--new` is the dashed New flow row). Steps opens the ordered list in a sheet (`wp-sheet__actions`); Duplicate opens a copy in the editor; only an own flow has Edit. A built-in flow is never edited in place. Round 10 reworked this page: see "Added in round 10" (one item per scenario with its tool chain; Every step and Make your own replace Steps and Duplicate; `data-kind` and `--new` are no longer drawn).

**Flow editor** (screens/03). `.wp-app__content.wp-board--page` is the wide board. `wp-flow-name` (`__from`) holds the name and what the flow was copied from. Rows: `wp-flow-step--edit` with a `wp-verb`, a switch (`data-off` keeps a switched-off step in place, dashed and quiet) and `wp-flow-step__limit` inside the opened step. `ul.wp-step-kinds` > `button.wp-step-kind` (`__limit`): the five kinds a pilot can add. `ul.wp-limits`: what wayPoint cannot do, said where the pilot edits or decides. The sim's step is pinned; a check comes from a list of things wayPoint can read; an ask of your own closes with Done because wayPoint cannot see it. On the tablet the page is read only.

**Side paths** (screens/06). Built from the flight screen's own parts; no new component. The recovery sheet is the wide dialog. Away mode, pause, runway change and "does this plan belong" are quiet lines or asks in the action bar; go-around and diversion are drawn on the profile strip.

**Profile strip tool.** `tools/profile-strip.mjs` takes three more options: `gapEnd` (with state `gap`: the end of an unrecorded stretch, shown hatched with its two times), `late` (minutes lost: shifts the estimates not yet passed) and `noPlan` (with state `empty`: Free flight before off blocks, an empty arrival cap and "No plan: the line draws itself as you fly").

**Prepare and Connections.** `04-prepare.html` frames 32 to 35 (27 to 30 before round 10): Prepare for vAMSYS offline, SimBrief offline, Free flight and the pilot's own flow, so every Start button of `08-start.html` leads to a frame. `10-connections.html` frame 4: an identifier skipped at first run ("Not added yet", the field open in its row).

**Insights.** The three type cards have their own outlines (A320, the longer A321, the 737-800 with its low nose and dorsal fin). Passport cards without a drawn airport page are not links.

**Retired.** `wp-old-story` (no frame needs it). `onboarding-wizard.md`, `review-round2.md` and `round1/` moved to `archive/`.

**Words.** `content-guide.md` section 25.

## Added in round 7

Spec 8 and 9; work-order items C8, E1 to E6, G1. Gallery: Charts, Debrief and Insights parts, States.

**Profile strip.** The plot is taller inside the strip: `--height-profile` is 148 px (was 120), the ground line sits at 81 % and the sky starts at 26 %, so the plot is about 81 px tall (was about 55). The altitude scale is in two parts: the lowest 5,000 ft take a fifth of the plot and the rest runs evenly to FL380, for the plan and the flown line alike, so the go-around bump is readable beside the aircraft. The tablet strip stays 96 px. `tools/profile-strip.mjs` and the probe in `screens.js` share the geometry; every strip in the screens, the template and the gallery was written again by the tool. The go-around example now shows 22:06Z, when the aircraft is level again past the bump. `wp-profile--debrief` (`--height-profile-debrief`, 280 px; `__level`, `__level-name`) is the strip continued in the debrief, with level lines and no Flight record button.

**Charts** (gallery "Charts"). Hand-built SVG, no chart library. One small set of parts, placed in percent of the plot so a graph stretches and its text stays upright:
- `figure.wp-chart` (`--sm` 120 px, default 176 px, `--lg` 240 px, `--xl` 360 px, `--map`, `--fit` for fixed-size grids, `--grow` to take the height a stretched row leaves; `data-state="empty|loading"`) > `.wp-chart__plot` > `svg.wp-chart__svg`, then `ul.wp-legend` or `figcaption.wp-chart__caption`.
- Axis and gridline: `__axis`, `__grid`, `__tick` (`--words`). Series: `__line[data-series="1..4"][data-kind="median|plan|flown|dash"]`, `__area`. Points: `__dot[data-kind="solid|off|now"]`, `__mark` (diamond, square), `__best` (star), `__ring`. Band: `__band`, `__band-edge`. Bar: `__bar[data-series][data-kind="quiet"]` with the patterns `__pat-bg`, `__pat-ink`, `__pat-dot` (series 2 hatched, 3 dotted, 4 lined). Heat: `__cell[data-level="0..4"]` with `__cell-n`; calendar `__day[data-flights][data-kind="imported"]`, `__day-dot`. Annotation: `__note` (`--quiet`), `__note-num`, `__leader`, `__gate`. Lanes and spans: `__lane`, `__seg`, `__seg-name`. Empty: `p.wp-chart__empty`.
- Rules: a series is never told apart by colour alone (dash, mark, pattern or a direct label too); one baseline; hairline gridlines; at most three annotations; a legend drawn with the chart's own marks; the empty state keeps the axes and says what will appear and when; nothing is drawn from one point.
- Tokens: `--color-chart-grid`, `-axis`, `-series-1` to `-4`, `-band-bg`, `-band-edge`, `-heat-1` to `-4`, `-land` in both themes (primitives `--p-heat-night-*`, `--p-heat-day-*`); `--height-chart-sm|md|lg`, `--height-map`. `tools/check-tokens.mjs` checks them: 142 pairs, 0 failures.
- `wp-map__land|grat|arc[data-weight="1..4"]|airport[data-home]|code|count`: the route map, a simple outline drawn by hand (no tiles, no map data). `wp-runway__aim|past|keys`: the runway plan view of the touchdown card and the airport page. `wp-squares` (`--goal`; `__sq[data-state="stable|unknown"]`, `__item[data-now]`): stability squares.

**Page parts.** `wp-page` (`__head`, `__title`, `__sub`, `__crumb`, `__lead`, `__tabs`, `__row --3|--4|--wide|--aside|--stretch|--keep`, `__stack`), `a.wp-tab[aria-current="page"]` (tabs that are links), `wp-panel` (`__head`, `__title`, `__sub`, `__tools`, `__reason`; `data-state="unknown"` is dashed and quiet), `wp-stats` (`--sm`; a row of `wp-vital`), `wp-facts` (`--3`, `--4`), `wp-table`.

**Debrief.** `wp-debrief-head`, `ol.wp-times` (`__stop`, `__plan`, `__actual`, `__delta`, `__leg`, `__dur`, `__what`), `wp-score` (`__parts`, `__part[data-state="left-out"]`, `__meter`, `__why`, `__total`, `__number`, `__from`, `__cond`; `data-state="parts-only"`), `wp-coach[data-kind="good|try"]` (`__mark`, `__kicker`, `__line`, `__history`, `__tools`), `wp-touchdown` (`--stack`; `__lead`, `__say`), `wp-verdicts` and `wp-verdict[data-stable]`.

**How the score is shown** (spec 8.5). Parts first, each with its points, a meter and one line of why; the number second, labelled wayPoint score with what it is from ("from all 5 parts", "from 2 of 4 parts"); the conditions beside it; How scored one tap away. A part that can't be measured is left out, dashed, with its reason, never a zero. The first three flights on a type show the parts only. A go-around is listed as a condition and scores nothing down.

**Insights.** `wp-goal`, `wp-milestones` (`--rows`) and `wp-milestone[data-state="next"]`, `wp-type-card` (`__art` is a simple outline aircraft), `wp-passport` with `wp-city-card__stamp`, `wp-logbook` (`__head`, `__row[data-state="imported"]`), `wp-caught`, `wp-imported`, `wp-seed`, `wp-state[data-state]`.

**States** (gallery "States", spec 9). Component states: a grid of every interactive component across rest, hover, focus, pressed, selected, disabled, busy and invalid in both themes, forced by `gallery-states.css`. A disabled checkbox, radio or switch now has a neutral fill and a grey mark, so it reads as disabled and not as a pale accent; checkboxes and radios gained a pressed state. Data states: the twenty names of spec 9, each with an icon, a colour role, wording and an example on a value and on a tool row. Screen states: first run, empty, loading, ready in part, service not answering, read only and sim silent as small examples from Insights and the Logbook, then the ten names of spec 9 and where each is drawn.

**Icons.** `insights`, `target`, `award`, `import`, `lock`, `note`, `bars`, `mute`.

**Words.** `content-guide.md` section 24 (debrief, Insights, states). Section 21 no longer holds ask strings: every ask string lives in section 23.

## Added in round 6

Prepare (`screens/04-prepare.html`) follows the flight screen skeleton: the strip, a Now band for Prepare (countdown to planned off blocks, the checks in words, loading, the runway in use, QNH), then one thing at a time under it, and the Ahead column with the departure card. New components, all in the gallery under "Prepare and Connections":

- `wp-run` (`__head`, `__title`, `__note`, `__steps`, `__step[data-status="ok|starting|waiting|with-sim|failed"]`, `__name`, `__state`): the run of program starts, on the page only while it runs. Tools that come with the sim are one dashed step. `failed` is the only red.
- `wp-plan` (`__head`, `__title`, `__check[data-status]`, `__facts`): the plan as picked up: two city cards and four facts, with the check against the typed pair in its head.
- `wp-differ` (`__title`, `__pair`, `__side`, `__label`, `__value`, `__line`, `__actions`): two tools disagree. Both values with their source, one sentence, at most two plain buttons; wayPoint picks neither, so no primary.
- `wp-loading` (`__title`, `__item`, `__name`, `__figure`, `__note`) and `wp-progress__bar` with `wp-progress__fill-rect` (an SVG progress bar, so screens need no `style=`): fuel and boarding as grey progress, never amber. No figure where the source has none.
- `wp-briefing` (`__head`, `__body`, `__rwy`, `__facts`, `__online`, `__freq`, `__none`, `__ahead`): the briefing before connecting; reuses `svg.wp-runway` and `wp-wx`.
- `wp-also-group`, `wp-also--col`, `wp-also__title`, `wp-also__state[data-status="ok|mismatch"]`: two titled lists side by side (the checks in words; the plan's figures). `wp-vital__value--words` and a progress bar inside a vital.
- Ask additions: `wp-ask__remind` (one reminder inside the line), `wp-ask__fact` (a value wayPoint filled in, not a button), and the queue with every ask of the flow: `wp-ask-queue__item[data-state="closed|current|later|skipped"]` holding a `div` or `button.wp-ask-queue__row`. Only a later ask is a button.
- `screens.js`: `data-swaps="{id} {id}"` hides the pressed button and shows the named ones. An ask wayPoint cannot see uses it: "Open {tool}" turns into "Done" after one press.
- Connections: `wp-connections` (`__head`, `__cols`, `__col`), `wp-conn-group`, `wp-conn[data-status="ok|needs-you|optional"]` (`__main`, `__name`, `__value`, `__flows`, `__state`, `__action`, `__quiet`, `__edit`, `__proof`). Change is a disclosure that opens the row's field in place.
- Start card: `wp-flow-pick__extra` (one optional labelled field with a hint; the callsign of the SimBrief flows). Identifiers (SimBrief, VATSIM, the airline's site address) are asked only at first run and changed only on Connections: no flow card ever shows a field for one. A flow whose setup was skipped shows one quiet line, "Finish setup for this flow", and a link to Connections.
- Durations: "1 h 05 min" in running text, never a bare "1 h 05"; under an hour "42 min". As a large value the unit letters are set like the other units: `<span class="wp-vital__value">1<span class="wp-vital__unit">h</span>05<span class="wp-vital__unit">min</span></span>`. `tools/profile-strip.mjs` writes them this way.
- Tools sheet everywhere: one list in flow order (Active Sky, the sim, the aircraft, GSX, Any2GSX, vPilot, Pegasus, SimBrief, VATSIM data), one state word each, the rack head in words ("All running", "Starting", "1 didn't start"). `wp-tool-rack__group` is no longer used on screens.
- Tokens: `--p-size-88`, `--width-nav-rail` now 88 px, `--width-ask-queue-wide`, `--width-briefing-airport`.

## Added in round 5

- `wp-profile` (`--compact`; `__cap--dep|--arr|--empty`, `__art`, `__airport`, `__block`, `__chart`, `__svg`, `__plan` (`--none`, `--divert`), `__flown`, `__flown-fill`, `__gap`, `__hatch`, `__dot--plan|--actual|--est`, `__label`, `__delta`, `__mark`, `__next`, `__stage[data-state]`, `__aircraft[data-state="stale"]`, `__ghost`, `__probe`, `__record`): the profile strip. It replaces `wp-stage-line`, which is removed together with its tokens.
- `wp-now-band` and `wp-vital` (`--lead`, `--art`; `__main` (a button), `__label`, `__value`, `__unit`, `__flag`, `__also`, `__plan[data-tone]`, `__art`, `__text`; `data-state="plan|stale|unknown"`).
- `wp-measure` (on `wp-popover`): `__kicker`, `__rows` (a `dl`), `dd[data-state="stale"]`.
- `wp-ahead` (`__title`, `__list`, `__item[data-next]`, `__icon`, `__text`, `__name`, `__note`, `__when`, `__min`), `dl.wp-also` (`__row[data-state]`, `__note`), `wp-city-card__wx` with `wp-wx`, `wp-wx__head`, `wp-wx__note`.
- `svg.wp-runway` (`__strip`, `__paint`, `__number`, `__wind`, `__zone`, `__touch`, `__ring`): the small runway and wind drawing, from Taxi out to Taxi in; with `__touch` it shows the touchdown point on the first 1,200 m. `ol.wp-gates` (`__gate[data-passed]`, `__light`): the two approach gate lights.
- `wp-tool-strip__dot` (`data-state="partial"`), `wp-tool-strip__word`; `__count` and `__open` are removed.
- `tools/profile-strip.mjs`: writes the profile strip markup from the example flight, so every screen uses the same numbers.
- `screens.js`: the profile probe (pointer, tap, arrow keys, Esc) and marker taps.
- Tokens: `--height-profile` (120; 148 since round 7), `--height-profile-compact` (96), `--width-profile-cap` (176), `--width-profile-cap-compact` (160), `--size-runway` (96), `--p-size-176`. Removed: `--stage-line-icon`, `--stage-line-icon-current`, `--stage-line-current`.
- `screens/05-in-flight.html` is rebuilt: one normal frame per stage (Taxi out to On stand), Cruise on the tablet, "How measured" open on a live and on a stale value, the tools sheet, a go-around on the strip. The away mode, diversion and return-to-stand frames are not in this file any more; they come back with their own work-order items.

## Added in round 4

- `wp-app--strip`: the shell without the right column; `__side` is a sheet at every width, with a scrim. Content up to `--width-main-wide` (1120).
- `wp-board` (`__main`, `__aside`): the freed width. The Now card and what follows it take the main track; the city card (full skyline) and the launcher row take a 320 aside (280 at 1100 px or less), sticky.
- `wp-tool-strip` (`__tiles`, `__count`, `__open`, `__forward[data-status]`, `__text`, `__name`, `__state`), `wp-tile-badge[data-status]`.
- `wp-ask` (`__tile`, `__body`, `__title`, `__line`, `__close[data-close]`, `__values`, `__value`, `__actions`, `__later`, `__later-count`, `__when`; `data-tone="warning"`), `wp-ask-queue` (a popover: `__list`, `__item`, `__text`, `__title`, `__when`, `__close`, `__note`), `wp-stage-line__ask`, `wp-stage--ask` (`data-ask="skipped"` dashed) in the Flight record.
- Start screen (08): `wp-start`, `wp-flow-picks` (a radiogroup), `wp-flow-pick` (compact; the checked one is featured: full width, From and To, a quiet line on what Start does with the pair, the primary Start), `wp-to-slot` for both airports (`__input`, `__result` with one city card per known code, `__empty`). Every flow asks for From (prefilled with where the aircraft parked) and To; vAMSYS flows then open the airline's booking page for that pair (first ask: "Book LBSF to EDDF in vAMSYS", closes when the plan arrives; wayPoint checks the plan's airports against the pair), SimBrief flows open SimBrief's planning page with both filled in. `screens.js`: `data-icao-for` resolves a typed code; `data-icao-gate` on both inputs keeps Start disabled until both resolve (`data-icao-optional`: Free flight's To); `data-icao-text` echoes the code in the quiet line.
- Icons: `eye`, `eye-off`, `copy`, `hand`. Tokens: `--icon-size-2xs`, `--width-main-wide`, `--width-board-aside`, `--width-board-aside-narrow`, `--width-ask-queue`, `--width-chain-step`, `--height-to-slot`, `--height-city-art-trip`; primitives `--p-size-10`, `--p-size-1120`.
- Retired from the flight screens: `wp-tool-rack-summary` and the "Next for you:" label (the classes stay for 07).

## Added in the round 3 polish

Folded in from the screens' local styles (see the gallery's "Variants from the screens"):

- Stage line (removed in round 5, see the profile strip): bigger pictograms (`--stage-line-icon` 32, current `--stage-line-icon-current` 36 in a 52 disc), `__count`, `__mark--on`, `__stop[data-state="skipped"]`, a mark row inside the line.
- `wp-city-card`: the default is stacked (words, then a full-width skyline band, `--height-city-art`); `--compact` keeps one row; new `--slim` (with `--compact`) for a card that shares its row. `wp-trip` (`__leg`): two default cards with the leg between. `wp-split`: a slim card beside a row.
- `wp-icon-tile--xs`, `wp-icon-tiles` (a cluster); `wp-flow-tiles` (`--sm`), `wp-flow-card`, `wp-flow-row` (`__main`, `__title`, `__meta`), `wp-section-head`.
- Flow steps: the status icon leads the state line; `verified` is quiet (muted); edit rows take the tool's tile; `wp-drag-handle` has a raised face and a pressed state, `--fixed` for a step that cannot move.
- `wp-menu--wide`, `wp-menu__item--rich`; `wp-list-row__suffix` (a version on the name line), benefit lines in list rows, `wp-list--dense`, `wp-account`, `wp-input--short`; choices with a tile; `wp-checkbox[aria-disabled="true"]` drawn disabled.
- `wp-tile--wide`, a stale group greys its airport code, `wp-now-card--matrix`, `wp-app__main--end` (review frames only), the wizard hero (`wp-wizard__hero`, `__hero-mark`, `__welcome`), `wp-wizard__body--tight`, `wp-wizard__count` with an icon.
- The toast viewport sits above the action bar. Icons: `off-blocks`, `vertical-speed`.
- Tokens: `--stage-line-icon-current`, `--icon-tile-xs`, `--width-city-art-slim`, `--height-city-art`, `--p-size-52`, `--p-size-96`, `--p-size-120`.

## Added in round 3

- `wp-app__line` and `wp-stage-line` (the component is removed in round 5; the slot now holds `wp-profile`): the stage line slot and component (`__stops`, `__stop[data-state][data-gap]`, `__glyph`, `__name`, `__fact`, `__mark`, `__record`; `--narrow`). `wp-app--stages`, `wp-app__stages` and `wp-stage-summary` are retired (hidden).
- `wp-sheet`: a side sheet dialog (`__head`, `__title`, `__sub`, `__body`; `--start`), used for the Flight record.
- `wp-stage-rail` now lives only in that sheet; markers hold the stage pictograms, done stages are ringed, no ticks.
- `wp-city-card` (`--compact`, `--interactive`, `[aria-checked]`) and `wp-skyline`; skylines from `skylines.js`.
- `wp-airport` (`--lg`, `--sm`, `--planned`) and `wp-route` (`--lg`, `__leg`, `__planned`).
- `wp-icon-tile` (`--sm`, `--lg`, `data-tint` slate, azure, cyan, teal, olive, sand, copper, rose, plum, indigo) and `wp-icon-label`.
- `wp-benefit`: the one-line benefit under a not connected tool.
- `wp-diff` (`__amount`, `data-direction`): a difference in words.
- `wp-list-row--boxed`; `wp-now-card__title` with a leading icon; tile labels with icons.
- Interaction states for cards, rows, nav items, segmented controls, tabs and the stage line.
- Tokens: `--color-tint-*-bg/-fg`, `--color-skyline-*`, `--width-sheet`, `--width-city-art-min`, `--icon-tile-sm/md/lg`, `--stage-line-icon`, `--stage-line-current`. `--width-side-panel` is 320 (was 280); `--width-stage-rail` is gone.

## Added after review round 2

- `wp-term`: an inline button with a dotted underline; `aria-expanded="true"` or `[data-popup-open]` while its InfoPopover is open.
- `wp-anchor` (`--fill`): placement helper for menus, popovers and tooltips drawn open in a static frame. The popup goes below, start-aligned; `data-side="top"` puts it above, `data-align="end"` end-aligns it. Replaces local `s-anchor`, `s-menu-up`, `g-anchor`, `g-float-*`.
- `wp-field__row`: an input or select with a button beside it. `wp-field__notice`: neutral line with Retry for a service that didn't answer. `wp-field__error` is now amber.
- `wp-dialog__cols`: three equal columns inside `wp-dialog--wide`.
- `wp-now-card--compact`: same markup, smaller; the title and head share the first row.
- `wp-flight-header__network[data-status]`: online, not-connected, offline, unknown.
- `wp-status-row[data-status]`: new `stale`, `paused`, `unknown`.
- `wp-nav-rail__foot[data-status]`: ok, running, paused, stale, idle, failed (one word each).
- `wp-compare thead .wp-compare__sub`: the plan's source and age, once, in the header.
- Icons: `unknown` (question mark, "Not known"), `paused`, `loader` (static, same as `running`); `idle` is now a power glyph.

## Components added in the merge

- `wp-app` (`--side`): the shell grid; `__side` becomes a sheet with `[data-open]` at 1100 px or less. (`--stages` and `__stages` retired in round 3.)
- `wp-nav-rail`: seven labelled items (Connections since round 6, Insights since round 7), `aria-current="page"`, sim state in `__foot[data-status]`.
- `wp-flight-header`: route, callsign, meta, badges, `wp-clock`; `__title` when there is no flight.
- `wp-action-bar`: one ask or one quiet line (round 4; was "Next for you:") and at most one primary; `--action-bar-h` lifts toasts above it. The `wp-toast-viewport` is a direct child of `wp-app`, so it stays in the main column and never covers the tool rack.
- `wp-banner`: global strip under the header; tones info, needs-you, mismatch, neutral (no red).
- `wp-stage-rail`, `wp-stage`: `data-state` done/current/upcoming, `data-status` on subs, `--sub`, `--loop`, `--gap`. Since round 3, only inside the Flight record sheet.
- `wp-stage-summary`: retired in round 3 (the stage line replaces it).
- `wp-now-card`: `data-tone` needs-you, mismatch, info, danger or none; badge, title, values, one-line instruction, at most one secondary.
- `wp-compare` (table) and `wp-compare-row`: plan, live, the difference in words (`wp-diff`, since round 3).
- `wp-check-summary`: count line with "next check" and the ghost Recheck now.
- `wp-tool-rack`, `wp-tool-rack-summary`: the right panel and its tablet row.
- `wp-status-row--dense`, `data-status` failed, idle, other-tool; `__count`, `__note`.
- `wp-tiles`, `wp-tile`: instrument tiles in a wrapping flex row (no holes); `data-state` stale or unavailable.
- `wp-source-group`: one source and age over several values.
- `wp-sourced-value--text` (words, sans) and `--meta` (source · age only).
- `wp-disclosure`: `<details>` that folds what needs nothing.
- `wp-segmented` (`--fill`): two to four exclusive options.
- `wp-file-field`: chosen path and Browse; `data-empty`, `aria-invalid`, `data-disabled`.
- `wp-flow-step--edit`, `wp-drag-handle`, `wp-drop-line`: the flow editor; Remove sits inside the opened step.
- `wp-flow-step[data-state="other-tool"]`: in progress in another tool, with a count.
- `wp-wizard`: centred column with `wp-steps`, Back / Continue footer (round 8: Skip sits beside each identifier).
- `wp-dialog--wide`, `wp-field__success`, badge `data-tone="stale"`, progress `data-tone="neutral"`, busy primary (`aria-busy`), wrapping `wp-step__label`.
- Utilities: `wp-only-wide`, `wp-only-narrow`, `wp-only-touch`, `wp-hide-touch`.

## Checking tokens

Components use semantic tokens only: no raw hex, px or ms in `components.css`. The one literal is the 1100 px breakpoint (media queries cannot read custom properties). To check, from this folder:

```sh
node tools/check-tokens.mjs tokens.css --summary   # contrast and theme parity, must report 0 failures
grep -nE '#[0-9a-fA-F]{3,8}\b|[0-9]px|[0-9]ms' components.css   # only the 1100px / 1101px media queries
grep -c $'\u2013\|\u2014\|\u2212' tokens.css components.css icons.js skylines.js gallery.html README.md content-guide.md screens/*.html screens/screens.js   # en dash, em dash, minus: 0 in each
```

## Added in round 15

- **Phone, under 600 px** (design review 1): the rail becomes a four-place tab bar at the bottom edge; header and bar stack, the bar's action full width; Fly is one column; a pick row is two lines (time and destination, then callsign, types and block time); the flight screen keeps the state line, the lead value, two more values and the next thing, and the profile strip shrinks to a line between the two airport codes. Check it in a 390 px frame, not a 390 px headless window (headless Edge clamps the window wider).
- **Steps container** (6j): the round-15 column rule applies only to `.wp-steps:has(> .wp-steps__item)`, so the wizard's horizontal `ol.wp-steps > li.wp-step` line keeps its row.
- **Motion** (design review 2 and 3; the owner's motion mock): three movements and no others. *Working*: `ol.wp-steps`, only the step being done has a turning ring (one turn per 1.2 s, linear); a finished step fades in its tick in 150 ms; `.wp-steps__bar` slides in 300 ms. *Changed*: `span.wp-changed[data-changed]` holds a soft accent fill for 2 s and fades over 600 ms; `span.wp-changed__was` says the old value once. *Progress*: `div.wp-countdown` empties its ring linearly with Stop beside it, then a green tick for 1 s. Tokens `--motion-*` and `--ease-linear` in tokens.css. Reduced motion: the same states, nothing moves (the ring is a still three-quarter ring, the fill comes and goes without fading, the countdown is a still arc). No widget and no always-on-top strip.
- **Dispatch progress** (since 1.0.2 on the pass: 13-fly frames 9 to 13): the lists give way to the start order; the pass holds Stop and says what is final ("The booking stays on vAMSYS"); the scenario controls are locked; the status line is plain text (`p.wp-dispatch-note`), not a hint.
- **Windows notifications** (16-settings frame 6): `div.wp-win-toast`, the Windows 11 toast drawn with the wayPoint diamond, only to check the strings (Windows draws the real one). Three kinds, each with its own switch in the new Settings tab Notifications, all on: wayPoint needs you (Open wayPoint at that ask), a countdown starting (Stop on the notification), Flight done (Open debrief). Shown only when the window is not in front. Strings in content-guide section 29. New icon `i-bell`.
- **Panels over the wallpaper** (16-settings frames 1 and 7): a slider in Settings › Appearance, 70 to 100 % solid, with a live preview (`div.wp-range-field` > `input.wp-range[data-panel-opacity]`, `div.wp-panel-preview`). Tokens `--panel-opacity` (100 %) and `--panel-opacity-min` (70 %); `--color-surface-card` is now `--color-surface-card-base` mixed to that opacity, only inside an app with a wallpaper. The clamp at 70 % and the tint under the panels keep text readable over any picture.
- **Loudness by fill, not hue** (design review 5, 6 and 12): quiet (text and icon), tinted, solid. Solid (the state's fg as fill, its bg as ink) only for needs-you badges, the one warning that is about to pass (the whole bar turns amber, larger title) and a failed badge standing alone. An ok state is quiet: its muted word alone, no tick (1.0.11, content-guide section 7). The "more later" count is neutral; `[data-for-you]` makes it the needs-you fill. In 04 frame 20 Open Pegasus is the primary and Done appears only after it was pressed.

## Added in round 16

The tools start (6o): movement only while wayPoint is doing something. Gallery: "The tools start, and loudness by fill (round 16)".

- **Starting** (`.wp-starting` on `.wp-icon-tile` or `.wp-steps__mark`, holding `svg.wp-arc`): the tile breathes (`--motion-breathe`, 2.4 s, alternate) and an arc turns round it (`--motion-arc-turn`, 1.2 s, linear). Started: on a step's mark `svg.wp-tick` draws in (`--motion-tick-draw`, 300 ms; a tile has none, its word says Running), and the line under the row or to the next step fills (`span.wp-steps__link`, `--motion-line-fill`, 300 ms). Failed: the tile shakes once (`--motion-shake`, 300 ms), then holds the solid danger fill.
- **Skeleton shimmer** (`.wp-skeleton--shimmer`): a list being read shows rows the size of what is coming with a slow sweep (`--motion-shimmer`, 1.6 s). A chart and a page still load with static blocks.
- **Calm, and switchable**: one-shots 150 to 400 ms, loops never faster than 1.2 s; `tools/check-tokens.mjs` checks both and fails otherwise. Every movement sits under `prefers-reduced-motion: no-preference` and `:root:not([data-motion="reduced"])`; Reduce movement in Settings › Appearance sets `data-motion="reduced"`. Reduced shows the end states: tick drawn, line full, failed fill, a still arc.
- **Loudness in the tool rows** (review 5, 6 and 12, the rule of round 15 applied): an ok row is a muted word with a green icon; a failed step and a failed or needs-you state word are solid pills (`--color-danger-solid` with `--color-text-on-danger`; needs-you's fg as fill). Colour is never the only sign: each carries its icon and its word, so the rows read the same in grey.
- **Countdown in the bar** (`.wp-ask__actions > .wp-countdown`): the ring alone at the button's height beside Stop; its words stay for a screen reader. The page starts the ring where the countdown stands, so a page opened late shows the same ring.
- **Notifications in Windows**: sent by the app (not the page) under the app id with the name "wayPoint" and the diamond (`brand/mark-256.png`); Stop on the countdown's notification is the bar's Stop, sent to the core. A test run (`WAYPOINT_TEST_UNSEEN_WINDOWS=1`) writes them to the log and shows none.
- `check-tokens.mjs` now follows a colour alias (`--color-tip-trigger`) and the card mixed to `--panel-opacity` (checked at its base), and the light blocks define `--color-tip-trigger` too.

## Added in 1.0.2: Fly by scenario, and the start order

- **Two airport fields** (`.wp-airport-field`, on the pass or in a `.wp-airport-pair`, and `__swap`): a code, an IATA code, a name or a city is typed into the field itself, and the value is an airport the directory knows; on an airline's flight To finds the flight the same way (`.fx-route--flight`). No other field on Fly finds an airport. Escape brings the airport before back; clear, swap, and the way back to the suggested airport. Gallery: "From and To, and the start order".
- **The start order** (`li.wp-flow-cap`, `.wp-flow-step__move`, `.wp-flow-foot`): what stands before MSFS and after it is ready, moved by two buttons that work by mouse, keyboard and touch.
- **The run says what it waits for** (`.wp-run__say`, `[data-halted]` with its one button).
- **How you fly** (`.fx-how`, three `.fx-card` about 60 px high): the scenario's name, one short line and its network switch on the card. On a phone three tiles and a short panel under them with the network. After Dispatch the cards are locked.
- **The pass** (`.fx-pass`): From and To, what is passed on, the chain of steps and Dispatch. After Dispatch the same pass holds the progress, Stop and the one primary press: "I've booked it" (vAMSYS) or "I've generated it" (SimBrief). An older plan adds "Use this plan" beside it. Where the pass is not in sight at once (a phone, or a flight page with no start order beside it) the press stands in the ask bar instead, never in both.
- **One thing to do elsewhere** (`.fx-book`): an icon, a title, a short line and one button. "Pick your flight in vAMSYS" and "Plan already made?" with "Check SimBrief for a plan".
- **Nothing is read without a press.** No words say that wayPoint finds a plan by itself. Replaced in 1.0.4 for the booking: see "Added in 1.0.4".
- Screens: `13-fly.html` is redrawn from the built page (17 frames); `14-flows.html` frames 5 and 6. The order of Fly's columns and the strip with Dispatch on a narrow screen are in the app's `fly.css`.

## Added in 1.0.4: SimBrief and vAMSYS inside wayPoint

- **SimBrief profile** (Fly, SimBrief, beside Aircraft): the same cell and list as Aircraft (`dl.fx-facts` > `div` with `button.fx-chip`, `div.fx-acpick`): Default first, "SimBrief profiles", then "Your saved airframes", with a search. It falls under Aircraft at 360 px.
- **Two lists on Fly for vAMSYS.** With "Book for me in vAMSYS" on: the airline's flights (13-fly frame 17), read when Fly is in front of the pilot with vAMSYS chosen, or on Read again, with "Reading your flights in vAMSYS." and Show the window meanwhile. Off, or when the list can't be read: `.fx-book` with Open vAMSYS. From shows the airport vAMSYS last showed, "Your airport in vAMSYS, read 19 Dec 08:10Z".
- **The switch** "Book for me in vAMSYS" (`.wp-choice--spread` with `wp-switch`) stands in the vAMSYS account and under the airline field of the first run (01 frames 4 and 5), always with its whole text.
- **No plate on a plate**: what stands on a see-through panel has no see-through fill of its own. `src/web/scripts/plates.mjs` checks it.

## Added in 1.0.4: the ticket is the page while Dispatch runs

Drawn in `proposals/dispatch-view/dispatch-view.html` (the owner's choice, 19 Dec); it replaces frames 9 to 16 of `13-fly.html`. Built in `DispatchRun.tsx`, `dispatchRun.ts` and the app's `fly.css`.

- **The ticket** (`.fx-pass--run`): the flight on the left, the steps on the stub (`.fx-stub`). No ask bar, no scenario cards, no second header line. The cards stay on Fly before Dispatch; after it the choice is one line on the ticket ("vAMSYS on VATSIM"), and Stop brings them back.
- **A step** (`.fx-step`, `data-state` waiting, working, needs, limited, done, off; `data-tone` needs, differs, failed, done). One is open. It holds the ask's sentence and one filled button at most; every other press is in "Other ways", the one that goes on without the step last. The sentence does not name the button that stands under it.
- **What differs** (`.fx-compare`): only that value, the plan's side and the other side. All values: Other ways, "Show the values to copy" (`.fx-copy-list`).
- **The apps** (`.fx-apps`) are inside Start, in their order. One that only waits says nothing. Start can be looked into before its time.
- **wayPoint's own limit** at myVATSIM: the step has a clock and says when; wayPoint files by itself then. Nothing to press.
- **Later for you** is the last row; a press on an ask in it brings it forward.
- **Sources once**: "From your plan, read 09:52Z." A value from elsewhere names its source; one that can't be read says so.
- **Sizes**: one height in every state on the desktop, a quarter larger from 1600 by 1000, upright under 1100, finished steps in one row on a phone. Steps move with `--duration-scene`; with reduced motion nothing moves.
- The ask bar stays on the flight page after Dispatch, and on Flows, Logbook and Settings.

## Added in 1.0.5: Start the rest

- **One ask for all that is missing** (`startRest`), in the Start step of the ticket, in the ask bar after Prepare, in the queue and in Ahead. Its filled button is "Start the rest". "Other ways" has "Start {vPilot} myself" per program, "They run already" and "Not this time", the last one last. Where wayPoint can start none of it, the filled button is "They run already".
- **The Start step** has its tick only when nothing is missing. Its word is the count or the one program by name, never "Started".
- The list of apps on the flight page (`.wp-run`) has no button of its own for a run that stands still.

## Added in 1.0.6

- **Keep the PC awake during a flight**: a second switch row in Settings, Window, on at first. Nothing else on screen says that it holds.
- **Charts** (`a.wp-button--ghost` with the external icon): an ordinary link to the plan's route in Navigraph Charts. On the ticket in the row of Stop, in that row's size; after Dispatch in the flight header beside "Track on VATSIM Radar" (`--sm`). Never filled, never twice on a page, not after the flight. Switch: Settings, Appearance.
- **Fly on from here** (`.wp-button--ghost.wp-button--lg`) stands left of the filled "Done" in the bar of the debrief of the flight just flown, never in one from the Logbook. It does what Done does and opens Fly with the cursor in To. The bar's line says first what is open: the report not seen as sent, and that the press also takes the pilot off VATSIM.
- **Still connected under the callsign before**: the File step waits with "Needs you", no filled button, and goes on by itself.
- **The callsign is taken**: the Connect step (and the ask bar) says so as "Needs you" with the one filled button "Connect anyway". No countdown, no "Check again": it goes on by itself when the callsign is free.
- **The vPilot row** on Connections says in its one quiet line when vPilot still runs wayPoint's older plugin.
- **ATC is calling you** (`section.wp-card.wp-card--compact.wp-atc`): what controllers sent the pilot, the first card of the board's aside, on a phone above the vitals. Rows of one muted line (who, frequency, time) and the text as sent; one ghost button "Clear". The texts are somebody else's: plain text, never a link.
- **Off VATSIM**: a "needs you" banner on the flight page while the connection is gone and wayPoint did not end it. No button.
- **ATC ahead** (`li.wp-ahead__item[data-atc]`): up to three rows at the top of the Ahead list, in plain size, the route's next point keeps the large one (`data-next`). A station that can't be placed is a last row of one muted line. "How measured" stands beside the panel's title (`.wp-ahead__head`). On a phone the ATC rows and the next point show.
- **Step away** (`.wp-button.wp-button--ghost` left of More, in More's size): in cruise while connected to VATSIM, nowhere else. From the press the bar is an ask bar with vPilot's tile until the return is over; the hand mark shows only where the pilot has something to do. One filled button at most, the other way beside it as a ghost. Two other ways stand behind Other ways. An open ask of the flight keeps the bar. The header badge reads "Away, offline since {20:31}Z" (`data-status="away"`, grey).
- **Settings, Notifications** has a second group of five switches under the quiet heading "In flight" (`h3.wp-booking__label`), without sample pictures. The line on when they show stays once, at the end. The lock card counts waiting messages under the asks.
- **Close my apps when MSFS closes** (Flows, at the foot) is on at first. The switch, the ticks and the countdown are as they were.

## Added after round 16

Settings in a column (app commit a114e74). Gallery: Tabs, "Side tabs" and "Settings layout"; screens: `16-settings.html` frames 1, 2, 6, 3 and 4.

- **Side tabs** (`nav.wp-tabs.wp-tabs--side`): the same `.wp-tab` links stacked in a column; the current one (`aria-current="page"`) is semibold on `--color-highlight-bg` with a bar on its left. `.wp-tab--apart` sets an item apart under a rule (Reset, at the foot).
- **Settings layout** (`div.wp-settings`): `nav.wp-settings__nav` (sticky) on the left, 180 to 220 px; `div.wp-settings__panel` on the right starts with `div.wp-settings__head` (`h2.wp-settings__title`, the page name, and `p.wp-settings__sub`, one line on what it holds), then the page's cards. Below 760 px the column becomes a scrolling row and the rule before the apart item turns upright.
- **The pages, in setup order**: Appearance (was Look), Window, Notifications, Phone and tablet (the tablet and the PIN together), then Reset apart (was General; the Reset wayPoint card). The place line is "Accounts, plugins, look, window, notifications, phone and reset." Words in content-guide `set.bar`, `set.page` and `set.reset`.
- **Gallery catch-up**: the whole events panel (`section.wp-events`, drawn in place) joins the badges and items of step 6m. Airport suggestions, "Where do I find it?", the sign-in refused in a window and the Reset sheet were already in "Airports, help and reset (round 17)".

## Added in 1.0.12: the loading in numbers that flip

- **Services at the stand** (`17-flight.html` frames 1 to 3 and 46 to 49, gallery "Loading in flipping numbers"): `g.ol-sv` a service, always Fuel, Cargo, Passengers: name, then `div.ol-count` or the state's word, over a bar of the whole width. A count fills the bar; at work without a count a short bar moves, and an old reading leaves the track empty; done is the full bar and the check; not known is the dotted line.
- **The number** (`b.ol-flip` > `span.ol-flip__place`): a digit that changed holds `.ol-flip__was` and `.ol-flip__now` and flips once in `--motion-flip` (300 ms). The other digits stand, nothing repeats, no script keeps time. Reduced motion and an old reading (`data-faint`): the number just changes.

## Added in 1.0.12: off-block time in a gentle colour

- **The sector's weather** (`17-flight.html` frames 6, 7, 43, 50 and 51): `section.ol-box.ol-wx` in climb and cruise. `ul.ol-rows.ol-rows1` holds the sim's readings (their source and age in `small`), then the plan's winds with the flag "plan"; `li[data-state]` is ok, stale, unknown or plan. Under them `ul.ol-wx__rows.ol-wx__warned`: a warning is `li[data-warn]` with its kind in `b`. `div.ol-stack` holds boxes that belong under each other in one column: the route ahead, the sector, the arrival's weather.
- **Off-block tones** (`17-flight.html` frames 1 to 4 and 34 to 38): `.ol-next[data-tone]` and `.ol-open__ticks[data-tone]`, off blocks only, with `calm` more than 15 min before, `near` from 15, `now` from 5, `late` from 1 min after. The countdown takes the tone; the minute ticks take it softly, the five-minute ticks in full. The ticks stand at every width down to 375 px: below 1120 px the line keeps them alone (no dotted line, no dot), ending where the next gate's column begins, and on a phone a margin short of the edge. The words stay ("in 12 min", "3 min late", the time tagged "plan"), so the colour is never the only sign. No movement, no sound, no notification for it. Tokens `--color-offblock-calm`, `-near`, `-now`, `-late` (aliases of ok, mismatch, needs-you and danger); `check-tokens.mjs` holds them to 4.5:1 and to four different colours in each theme.
- **No off-block time** (frame 37): a plain dash in the countdown's place (`.ol-next__when[data-none]`, hidden from screen readers), no colour, and "No off-block time on the plan" under it. A page that lost the core (frame 38) keeps the plan time, without countdown, ticks or colour.

## Added in 1.0.13: the Plugins page

- **Settings, Plugins** (`16-settings.html` frames 8 to 17; 17 holds variants, not a page): three groups, `section.wp-conn-group` each, with the rows of Flows in a plain form: `ul.wp-flow-steps.wp-flow-steps--lines.wp-flow-steps--plain`. No number, no box or tint, lines between the rows, the control at the row's end at every width. A row opens in place (`.wp-flow-step__panel`) with the fields, switches and lines the design system already has.
- **Flows** (`14-flows.html` frames 8 to 10): Account is a link to that service's row in Settings; "Book for me in vAMSYS" and "Connect vPilot for me" are in their opened lines, the other "for me" switches are the lines' own.
- **One home per control**: a setting is changed in one place. The other place says it in words with a link ("see Flows").
