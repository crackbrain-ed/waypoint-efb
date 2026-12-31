# The components of Line

Written by `tools/descriptions.mjs` from `descriptions.json`; change the words there.

Line is the design system of wayPoint: one line carries the flight, with type, space and one sky around it.

Each part below has its name, what it is for and its states.

The examples are invented.

## Screens

**First screen**: The greeting, where you are, an empty place for where to, and the box that still needs a choice. Type an airport or choose a flight, or open Events.

**Needs you before booking**: What the airline wants from you, in one amber sentence, with the flight ready below. Open vAMSYS and read the notice, then say so with the link.

**Ready**: The route, five boxes with the flight's choices, the six stops ahead, and the weather at both airports. Change a box, switch the weather to METAR, or press Dispatch.

**At work**: The step wayPoint is on, how long it has taken, and its small steps under the stop on the line. Nothing is needed. The stop and its steps show how far it is.

**Your turn while filing**: The mark Your turn, what VATSIM asks, and the step it belongs to on the line. Open the page and tick the box. wayPoint does the rest.

**Starting apps**: How many apps run, which one is starting, and each app under the stop Start. Nothing is needed.

**An app failed**: Which app didn't start, in red words, on its stop and in the row of apps. Start it again.

**Taxi out**: The runway, the values for taxi and take-off, Ground's frequency and Tower's after it. Taxi and call. Open Charts or Radar.

**Climb**: The level, the climb and the time to the top, with the line behind and ahead. Open Charts or Radar, or switch the arrival weather to METAR.

**Wrong altimeter**: The altimeter setting in amber beside the height, and what to set. Set standard in the aircraft. wayPoint does not set it.

**Cruise**: Distance to go, the flight's values, the frequency to call, and the line ahead with turbulence, ATC and the descent. Step away, open Charts or Radar, or switch the arrival weather to METAR.

**ATC calls**: The frequency as the largest figure, who is calling, and the mark Your turn. Tune the frequency in the aircraft and call. wayPoint does not tune it.

**Before you leave**: The frequency as the largest figure, the mark Your turn, and who must hear from you. Tell the controller, then press Leave VATSIM, or stay online.

**Away**: How long until you must be back, the point on the line where that is, and what wayPoint watches. Press I'm back.

**Callsign taken**: That someone else flies the callsign, and how long until you must be back. Look again, or stay away.

**Reconnecting**: The callsign wayPoint connects as, its three steps under the aircraft, and the time offline in grey. Nothing is needed. Check the squawk when it is done.

**VATSIM lost**: That the connection is gone, in amber and with its own shape in the header. Reconnect.

**Offline flight**: The flight's values without ATC. The line ahead is dotted, because no station is asked for. Open Charts, or switch the arrival weather to METAR.

**Approach**: The distance to the runway, height and descent, Tower's frequency, and the last points of the line. Call Tower. Open Charts or Radar.

**After landing**: The landing with its word, the times, what to try next time, and the whole flight as one line. Fly on from here, or open the Logbook.

**No sim**: That the sim is not connected. The aircraft is dim, the rest of the line is dotted, and there is no sky. Start the sim. wayPoint connects by itself.

## Typography

One typeface, B612, for everything: text, codes, times, figures and the METAR. It was made for Airbus cockpit screens, and its letters stay apart at a glance.

It comes in two weights, 400 and 700. A strong style is the same size as its plain twin, so a line keeps its height when a word turns strong. Letter spacing is normal in every style; only the dots of a PIN stand wider.

Below, 18/26 means a size of 18 px on a line of 26 px. The smallest text is 13 px, on a phone too.

| Style | Typeface | Weight | Size/line on a PC | On a phone | Use | Example |
|---|---|---|---|---|---|---|
| figure | B612 | 700 | 88/92 | 68/74 | The one large figure of a stage. | 104 |
| word | B612 | 700 | 64/72 | 40/50 | The one large word of a stage, when no figure leads. | Planning |
| ask | B612 | 400 | 64/72 | 40/50 | What is asked for in the place of the large word, while nothing stands there. | where? |
| call | B612 | 700 | 44/54 | 30/36 | The frequency to call next. | 126.700 |
| title | B612 | 700 | 34/44 | 26/34 | A page's title, a score, the greeting. | Hi, where do you want to go today? |
| value | B612 | 700 | 26/32 | 21/27 | A small figure at the top of a stage. | FL250 |
| lead | B612 | 400 | 18/26 | 16/23 | The sentence that says what is happening, and the unit of the large figure. | SimBrief generates the plan. |
| lead-strong | B612 | 700 | 18/26 | 16/23 | What was chosen in a box, and the title of a panel or a group of rows. | XX-AAA |
| control | B612 | 400 | 16/22 | 16/22 | Tabs, quiet choices, rows of a list and what you type. | Navigraph Charts |
| control-strong | B612 | 700 | 16/22 | 16/22 | Buttons, the chosen option, the name in a row. | Step away |
| body | B612 | 400 | 15/22 | 15/22 | All text that has no style of its own. | The booking in vAMSYS stays. |
| body-strong | B612 | 700 | 15/22 | 15/22 | The callsign, the route and the clock in the header, a name in a list, a figure beside a bar. | XEXA to XEXB |
| label | B612 | 400 | 14/20 | 14/20 | The word above a value, its unit, and a note under a row. | Ground speed |
| label-strong | B612 | 700 | 14/20 | 14/20 | The small step at work, and an airport on the globe. | Generate the plan |
| small | B612 | 400 | 13/18 | 13/18 | Words on the line and in charts, the label in a box, the four places. | Top of descent |
| small-strong | B612 | 700 | 13/18 | 13/18 | The place you are in, Your turn, the newest point of a chart. | Your turn |
| code | B612 | 400 | 14/22 | 14/22 | The METAR as it was sent. | XEXB 100950Z 29012G22KT 9999 |

- **Figures:** Every figure has the same width, so a value doesn't shake when it changes. Thousands have a comma. Example: 3,180 kg.
- **Units:** After the figure, a space between, in the label style and muted. The degree sign stands close. Example: 290° 12 kt.
- **Times:** Four figures and a colon. Z for Zulu, the word local for local time. Example: 10:39Z, 11:39 local.
- **Durations:** Minutes with the word, longer ones as hours and minutes. Example: 14 min, 0:40 h.
- **Levels and height:** FL and three figures. Height in feet, with STD, QNH or QFE beside it. Example: FL250, 1,800 ft.
- **Frequencies:** Three figures after the point, always. Example: 126.700.
- **Codes:** The callsign, an airport, a registration and a METAR are in B612 like all text, in capitals as they are written. Example: XAMPLE1, XEXA to XEXB.
- **G and ft/min:** G has two figures after the point and comes first. Example: 1.24 G, 150 ft/min.

Not:

- No size, weight or line height outside the named styles.
- No text under 13 px, and no drawing that shrinks its words with it.
- No capitals by style, no italics, no underline except on a link.
- No second typeface, and no monospace face for codes.
- Not two large styles on one stage.
- No strong text for a whole sentence, and no colour as the only sign that something matters.

## Components

### Icon

One sign, drawn with a single line weight. Use it beside a word, to find the word faster. Not alone, unless it has a spoken name.

States: small, normal, large. Where: all pages.

### AppIcon

The sign of an app or service. Use it before the app's name. Not as the only sign that an app failed.

States: plain, not running, running, failed. Where: Fly, Flows, Settings.

### Button

A press that does one thing. Use one filled button for the next step, quiet or link for the rest. Not for a choice that stays; that is a Switch or a Choice.

States: filled, quiet, link, busy, disabled. Where: all pages.

### Door

A number that opens what is behind it. Use it for a count in a sentence, a table or a figure where the page can show exactly what it counts. A 0 and a number without a page of its own stay plain words. Not for a word; that is a Button.

States: one number, several in a sentence, in a title. Where: Logbook.

### Tag

A short word that changes how the text beside it is read. Use it for Your turn, plan, likely, or STD and QNH. Not for decoration or a count.

States: plain, your turn, caution, not read. Where: Fly, Logbook.

### WorkingRing

A ring around a sign while wayPoint works. Use it beside the sentence that says what is happening. Not for a score, and never when nothing is going on.

States: turning, filling to a share, still. Where: Fly.

### Sentence

The one sentence that says what is happening or asked. Use one per stage, under the values. Not for a second fact; that goes in a list one press away. Your turn stands as the tag, then the sign, then the words.

States: plain, working, your turn, caution, failed. Where: Fly.

### StepNote

What a step of the flight is at, in two lines, with its presses. Use it for every step that needs a word: first what happened or what to do, then why and what comes next. One filled button at most. The ways out are links, on with it, without it, stop. A place that was looked at is a row under it. Not for a fact that asks nothing; that is a Sentence.

States: waits, tries again, your turn, failed, skipped, with rows, its words and its presses apart. Where: Fly.

### Value

A small figure with its label and unit. Use it for a figure the pilot reads at a glance. Not for one already shown elsewhere on the page. An arrow beside the wind shows where it blows to. For ATC it holds the station, its frequency and the next one, each with the sign of its kind.

States: normal, old, no reading, a second line, opens a list, its figure opens the flights behind it, wind with its arrow, ATC station. Where: Fly, Logbook.

### LeadValue

The one large figure or word of a stage. Use it for what matters most right now. Never two on a page.

States: figure, word, old, no reading, a second line, words that go on in another line, opens a list. Where: Fly, Logbook.

### ValueGrid

The large value and up to seven small ones, in line. Use it for the top of a flight stage. Not for a table of flights.

States: two rows, one row, three columns on a phone, two with long units. Where: Fly.

### Digits

Figures that roll when they change. Use it inside a value that changes during the flight. Not for codes or typed text.

States: rolling, still. Where: Fly.

### MoreList

The facts behind a value: plan, reading, source and age. Use it one press away from a value or a stop. Not for something the pilot must see now.

States: short, scrolling, a row that is a caution. Where: Fly.

### Switch

On or off, for a setting. Use it when the change takes hold at once. Not for a choice between two named things; that is a Choice.

States: on, off, busy or disabled. Where: Flows, Settings.

### Choice

Two or three short words side by side, with one chosen. Use it when every option fits and can be seen. Not for four or more; that is a SelectBox, or `LineOrBox`, which puts them in one line where it has room.

States: chosen, not chosen, being saved, disabled, small. Where: Fly, Logbook, Settings.

### Slider

A number in a range, with the number beside it. Use it when the result can be seen while it moves. Not for an exact figure; that is a TextField.

States: normal, moving, being saved, disabled. Where: Settings.

### PictureChoice

One picture out of several, each with its name. Use it for the wallpaper. Not for options that words describe better.

States: chosen, not chosen, being read, not to be shown, no room for another. Where: Settings.

### Row

A label on the left and one control on the right. Use it for one setting or one plugin. Not with two controls.

States: plain, with a note, with sign and version, with a caution, refused, leading on, open with rows of its own. Where: Settings.

### RowGroup

The rows of one section, some under a word of their own. Use it for the rows in a section of Settings; the section says its name. Not for a single row.

States: rows alone, rows under a word, with a press at the end of the word. Where: Settings.

### TextField

A line to type in. Use it for a name, a code or a key. Not when wayPoint already knows the possible answers; that is a SelectBox. The page turns a code into capitals as it is typed; the style never does.

States: empty, typed, being saved, refused with the reason, a secret, large. Where: Settings, first start.

### PinField

A field for the PIN, shown as dots. Use it for the lock and to set the PIN. Not for any other secret; that is a TextField.

States: empty, typed, wrong, wait, with the tablet's own keys. Where: lock screen, Settings.

### PinForm

The fields of a PIN and the button that saves them. Use it to set, change or take away the PIN. Not to unlock; that is one PinField.

States: empty, two that differ, refused at a field, wait, being saved. Where: Settings.

### ResetAsk

The question before something is taken away for good. Use it where the pilot must see what goes and what stays, and type a word. Not for a plain question; that is a Dialog.

States: with a word to type, without one, refused, on its way, done. Where: Settings.

### WindowsNote

How a notification looks in Windows, as a picture. Use it beside the switches of the notifications. Not for a message of the page; that is a Toast.

States: drawn. Where: Settings.

### Tabs

The places inside one page. Use them to move between parts of a page. Not to change a setting.

States: chosen, not chosen, scrolling on a phone. Where: Logbook.

### SettingRows

Settings drawn from what the page says of each. Use it where the settings come from the core and the page can't know them. Not for a setting of the page's own; that is a Row.

States: a switch, a press, a field, a box, open with rows under it, steps to read, the fields of a PIN, an address for a camera, pages outside, a paragraph, pictures to choose from, a slider, being saved, saved, refused, changed on the PC only. Where: Settings.

### SelectBox

A box that shows the choice and opens the full list. Use it when the list is long, needs search, or has options that are not available. Only a box that chooses a service, a network or a colour has a sign. Not to step through values one by one.

States: closed, open, choice missing, disabled, option not available, list being read, not read or empty, typed text refused. Where: Fly, Logbook, Settings.

### Scrim

The dim ground behind an open panel. Use it under a dialog or a bottom sheet, so the page behind is out of reach. Not under a small list on a PC.

States: clear, dim. Where: all pages.

### Popover

A panel beside the thing that opened it. Use it for a list or a few facts on a PC or tablet. Not for a question that must be answered; that is a Dialog.

States: wide, narrow. Where: all pages.

### BottomSheet

The same panel on a phone, from the bottom edge, with its title and a close button. Use it at phone width in place of a Popover. Not on a PC.

States: short, scrolling. Where: all pages, on a phone.

### Dialog

A question that must be answered before going on. Use it before something that can't be undone. The answer that can't be undone is never the filled button. Not for news; that is a Toast or a Banner.

States: open, answer on its way, long and scrolling. Where: Fly, Settings.

### Menu

A short list of things to do. Use it when there is no room for the buttons. Not to choose a value; that is a SelectBox.

States: plain, opens a window outside wayPoint, not available with the reason. Where: Fly.

### Toast

A short message that goes away by itself. Use it to confirm something small, with Undo where that works. Not for a caution or a fault.

States: plain, with a button, with a text to read, which stays longer. Where: all pages.

### AppShell

The frame of a page: places, header, top, line and foot. Use it once, around every page. Not inside another part.

States: PC, narrow, phone. Where: all pages.

### SkyGround

The sky behind the page, coloured by the sun's real height. Use it once, behind everything. Not to set a mood; without a known place or time it is one flat tone.

States: sky, picture with the sky over it, picture faded for the words, flat. Where: all pages.

### NavRail

The four places: Fly, Flows, Logbook and Settings. Use it once per page. Not for parts inside a page; those are Tabs. The page gives it wayPoint's mark.

States: here, elsewhere, locked, at the bottom on a phone with More at its end. Where: all pages.

### Sections

The list of a page's sections, and the one that is chosen beside it. Use it where a page has more sections than Tabs have room for, and each is long. A gap parts the groups. Not for the places; those are the NavRail.

States: chosen, not chosen, the list alone and the section alone where there is no room for both. Where: Settings.

### Header

Callsign, route, online state, airline and time in one line. Use it at the top of every page. Not for values that change during the flight, apart from the clock. A link out has its sign after the word, and is drawn only when it can be used. At 1000 px and less it is in the menu of the online state instead, with the same words.

States: wide, without links, phone. Where: all pages.

### NetState

Whether you are online, with a mark and a word. Use it beside the callsign. Not for whether an app runs; that is an AppIcon.

States: not yet, connecting, online, lost, away, offline, not known. Where: Fly.

### LockCard

The lock screen, with the PIN, the time and how many things wait. The places stand there too, and none can be pressed. Use it when wayPoint is locked. It shows nothing of the flight.

States: locked, wrong PIN, wait. Where: lock screen.

### Banner

One line across the page about wayPoint itself. Use it for an update or a failed backup. Not for the flight; that is the Sentence. Never two at once.

States: plain, caution. Where: all pages.

### Line

The whole flight as one line, from Book to the stand at the arrival. Use it once on the Fly page. Not as a progress bar for something else.

States: flown, flown offline, ATC online ahead, no ATC seen ahead, not known. Where: Fly.

### LineNode

A stop on the line, with sign, name and time. Use it for a step of Dispatch or a point of the flight. Not for the small steps inside one; those are StepsUnder. A skipped stop is struck through, and its last line says skipped. A stop whose mark the aircraft covers has its sign beside its name.

States: ahead, at, done, at work, your turn, failed, skipped. Where: Fly.

### AppStrip

The signs of the apps wayPoint starts, under the stop Start. Use it before and after the apps start, at most six and then a figure. Not while they start; StepsUnder names them then. On a phone only when one failed.

States: not running, running, failed, not known, more than six. Where: Fly.

### Aircraft

The booked type on the line at its real pitch, or a type of the logbook on its wheels. Use it to mark where the flight is, or to tell one type from another. Not as decoration.

States: normal, dim without the sim. Where: Fly, Logbook.

### SectorMark

Where the next ATC sector starts, with its frequency. Use it for sectors ahead. Not for the one you are in; its frequency stands at the top.

States: ground, tower, approach, control, likely. Where: Fly.

### StepsUnder

The small steps of an action, under their stop. Use it while wayPoint works on a stop, or when a step needs you. Under Start it takes the place of the AppStrip, never both. Not for the main steps of the flight.

States: to come, at work, done, your turn, failed, stopped, not known. Where: Fly.

### LineActivity

Movement on the line that shows work going on. Use it only while something is really happening. Not to make a quiet page livelier.

States: dots to a stop, rings at a stop, route being drawn, still. Where: Fly.

### WindArrow

An arrow that points where the wind blows to. Use it beside the wind in figures, or in the sky. Not without a reported or planned wind.

States: one to four heads by strength, gusts, planned as dots, old. Where: Fly.

### WindStream

The wind along a way flown, as a band and what runs in it. Use it around the line of a flight where the wind was measured. Its width, and how long and quick its streaks are, is the strength. Not for the wind across; that is the WindRound.

States: from behind, from ahead, under 2 kt, open where it is not known, moving, still. Where: Logbook.

### WindRound

The wind around the aircraft, seen from above. Use it beside the words of one minute of a flight. The way flown is up. Not without those words.

States: from any side, by strength, on the ground or not known, moving, still. Where: Logbook.

### WindRose

The wind of each landing, seen along its runway. Use it for the landings of one type or at one airport; each is turned by its own runway. Landing is up, and a landing stands where its wind came from. Not for a wind on the way; those are the WindStream and the WindRound.

States: within 20 ft of the centreline, farther off, not known, the newest, the chosen one with its air, beyond the drawing, moving, still. Where: Logbook.

### Stretch

A marked part of the line: turbulence, storms or time offline. Use it where the warning begins and ends. Not for a warning without a place; that is the Sentence.

States: warning, offline. Where: Fly.

### AwayMark

The point on the line where you must be back. Use it while the pilot is away. Not for other times; those are LineNodes.

States: normal, under 3 minutes. Where: Fly.

### WeatherBlock

One airport's weather, time, runway and ATIS. Use one per airport, at the foot of the page. Not for a value already shown at the top.

States: brief, METAR, Zulu only, no report, old, wind shear, the sim differs, opens a list. Where: Fly.

### Conditions

A drawing of the reported weather. Use it behind an airport's words. Not when nothing is reported.

States: cloud by amount and height, rain, snow, storm, fog, still. Where: Fly.

### CityBackdrop

The city behind its airport. Use it before the flight and after landing. Not in the air, nor over a chosen picture.

States: dim, bright, off. Where: Fly.

### Between

Distance and flight time between the two airports. Use it between the cities before the flight. Not in the air; To go says it there.

States: wide, narrow. Where: Fly.

### SunMark

Sunset or sunrise on the line, with its Zulu time. Use it when the sun rises or sets during the flight. Not for the light at the airport; the weather says that.

States: sunset, sunrise, stars. Where: Fly.

### StepList

The steps of a flight from top to bottom. Use it to choose who does each step. Not to show how far a flight is; that is the Line.

States: wayPoint does it, you do it, not set up, nobody switches it. Where: Flows, first start.

### AppRows

The apps wayPoint found, in the order they start. Use it to choose the apps and their order. Not to turn a plugin on or off; that is in Settings.

States: on, off, not found, first and last, open, under a word of its own. Where: Flows, first start.

### Chart

The space, name and axis words of every chart. Use it around each chart. What lies beyond the drawing has a sign at the edge, and its value in words. Not for one figure; that is a Value.

States: drawn, empty with a reason, one chosen with its words and the way on, several on one place. Where: Logbook.

### TrendLine

The last landings as a line or every landing as points, with the good band behind; or the scores. Use it for one measure over many flights. Not for fewer than two.

States: in the band, outside it, newest, chosen, not recorded, recorded in another measure. Where: Logbook.

### Bars

Names with a bar and a figure, or columns over time. Use them to compare a few amounts, or how many there were in each week, month or evening. Not for landings; that is a TrendLine.

States: empty, part filled, full; a column marked, chosen, stacked, not recorded, still to come. Where: Logbook.

### ScoreBar

A score as a number and one bar cut into its parts. Use it for the flight score. Not without a word on how it is scored. Where there is little room its parts are pressed, one open at a time.

States: scored, part not measured, parts to press, no score and why. Where: Logbook.

### ScoreParts

Each part of the score, with its points. Use it below or beside the ScoreBar. Not on its own when a score is shown.

States: scored, left out with the reason. Where: Logbook, Fly after landing.

### ProfileChart

The height you flew, over the height planned. Use it for one whole flight. Not for the last miles; that is the ApproachChart.

States: plan, flown. Where: Logbook, Fly after landing.

### ApproachChart

Height and speed on one approach. Use it for one landing. Not to compare several; that is ApproachLanes.

States: height, speed, gates. Where: Logbook, Fly after landing.

### ApproachLanes

The last approaches over each other, the newest bright. Use it to see a habit. Not to look into one landing; that is the ApproachChart.

States: newest, earlier as lines, earlier as the usual band, gear and flaps, a lane not recorded, beyond the drawing. Where: Logbook.

### GateDots

Whether each approach was stable at 1,000 and 500 ft. Use it for a row of approaches. Not to give a count; say that in words.

States: stable, not yet, not recorded, chosen. Where: Logbook.

### FormTape

Your first ten and last ten landings against the aim. Use it to show which way a habit moves. Not for one flight.

States: first, last, aim, first and last on one place, not recorded and then without a tape. Where: Logbook.

### Progress

How much is done and how much is to go. Use it for a goal with an end, such as hours on a type. Not for work going on; that is a WorkingRing.

States: empty, part filled, full. Where: gallery only.

### HowMeasured

A link to where a figure comes from. Use it under any figure wayPoint works out. Not for a plain reading from the sim.

States: how measured, how scored. Where: Logbook.

### TypeStrips

Every landing by aircraft type, with the middle marked. Use it to compare types. Not to compare flights over time.

States: soft or good, firm or hard, the middle one, no landing recorded. Where: Logbook.

### DayGrid

A square for each day, filled when you flew. Use it for half a year at a time. Not for hours or distance.

States: none, flown, imported, both, two or more, chosen. Where: Logbook.

### Globe

A globe with your airports and the routes between them. Use it with the list of airports beside it. Not as the only way to find an airport.

States: airport, chosen airport, route. Where: Logbook.

### EveningLine

The time from Dispatch to off blocks, in pieces. Use it to show where an evening went. Not for the flight itself; that is the Line.

States: wayPoint's step, a wait for a tool, the services at the stand, your own time, not told apart, a new plan. Where: Logbook.

### EveningSteps

The steps before off blocks, each with its middle. Use it to put one evening beside the evenings before it. Not for the order of the steps; that is the EveningLine.

States: with a middle, without one, not known, a line under the name. Where: Logbook.

### AtcLanes

Where ATC was online along each flight. Use it for several flights, a line for each. It says who was online, never that you spoke to anyone. Not for one flight on the way; that is the Line.

States: online, none seen, not known, no flight. Where: Logbook.

### EveningSlip

One evening from Dispatch to on stand, yours under the plan. Use it for one flight, to show where it left its plan. Its parts are pressed. Not for the steps before off blocks; that is the EveningLine.

States: a part marked, a part too short for its words, a part without its end, what stood out as a stretch or a point on the way, the wind on the way, rough air told and met, ATC online, the aircraft at a minute with what was so there, a part opened, nothing pressed, not known. Where: Logbook.

### UsualStrip

The values of one flight on the range of those before it. Use it beside the figure of a flight, to show what was usual and what was not. Not for a flight against its plan; that is the PlanSpread.

States: inside, outside, pressed with what opens under it, beyond the strip, too few for a usual, not known and why. Where: Logbook.

### TwoCounts

Groups side by side, each as a count and a bar. Use it to put two groups of flights next to each other. It says what goes together, never why. Not for one share alone; that is a sentence.

States: some, all, none. Where: Logbook.

### GroupRows

Groups under each other, each with its count and its value. Use it to split flights by one condition. All rows look alike and none is called better. Not for two counts beside a sentence; that is the TwoCounts.

States: a part of all, each flight with the middle, too few to say, not worked out yet, no flight. Where: Logbook.

### PlanSpread

Minutes against the plan, a point for each flight. Use it to show how far flights are from their plan, a row for each measure. Not for one evening; that is the EveningSlip.

States: last flight, each flight, the middle, not known. Where: Logbook.

### WayLines

One measure along a way, as it was told and as it was met. Use it for the wind of one flight, from its start to its end. Not for a measure over many flights; that is a TrendLine.

States: told, met, gaps, nothing to draw. Where: Logbook.

### AnswerList

Questions with their answers, one per row. Use it where the flights answer a question. A row with an answer opens its page, one without says what it waits for or why. Not for flights; that is the FlightList.

States: answered, changed, waiting, not known. Where: Logbook.

### RunwayView

The runway from above with each touchdown. Use it to show where landings came down. How much larger sideways is drawn always stands with it. The wind of the chosen landing blows over it, in its true direction. Not for the way to the runway; that is the ApproachLanes.

States: soft or good, firm or hard, the newest, the chosen one, touchdown not told, centreline not told, beyond the drawing, no landing with a place. Where: Logbook.

### PointField

Two values of each flight, one along and one up. Use it to show whether two values go together, as the wind across and the place on the runway. It says what goes together, never why. Not for one value over time; that is the TrendLine.

States: each flight, the newest, the chosen one, the second value not told, beyond the drawing, nothing to draw. Where: Logbook.

### TwoHeights

The heights of two flights, the landings one above the other. Use it to set one flight beside another. Both have one scale, and a break stays a break. Not for a flight over its plan; that is the ProfileChart.

States: both flights, one without a height, a break, neither. Where: Logbook.

### Stamps

Airports you have been to, with city and date. Use them for the newest airports. Not for the full list.

States: home, visited, no city drawing, with a page of its own. Where: Logbook.

### FigureTable

Rows with the same figures each, in columns. Use it for types, airframes, routes and landings, where a pilot compares figures down a column. On a phone each row has its figures under its name. Not for flights to look through; that is a FlightList.

States: with a page of its own, still, a figure missing, phone. Where: Logbook.

### FlightList

Your flights, one per row. Use it to find and open a flight. G comes first, ft/min and its word after it. With columns of its own it has what stood out, the block time and the score too. Not to compare them; that is a chart.

States: recorded, not recorded, with columns, phone. Where: Logbook.

### EventList

Events of your airline and VATSIM at your airports. Use it when an event is on or near. Not drawn when there is none.

States: with a time, with an end date. Where: Events page, from Fly.

### EventLine

An event at an airport, in one line above its weather. Use it when an event counts at that airport for this flight. A press opens the Events page. Not for the full list, not after landing, and not on a phone.

States: one event, not pressable. Where: Fly.

### Greeting

What the first screen asks before a flight is chosen. Use it once, over the field for where to. Not when something is asked or wrong; then the Sentence stands there.

States: with a name, without, with a second line. Where: Fly.

### WhereTo

The route in large, with a field in the place of where to. Use it on the first screen, until a flight is chosen, and small beside the question whether the flight goes to another airport. Not for a second airport field in the form.

States: empty, being typed, with airports to press, small. Where: Fly.

### SetBy

What the airline has set for the flight, with a link to the events. Use it once, under the boxes. Not for anything you can change there.

States: with facts, only the link. Where: Fly.

### QrCode

wayPoint's address for a phone's camera. Use it with the address in words beside it. Always dark on white, in Light and Dark.

States: drawn. Where: Settings.
