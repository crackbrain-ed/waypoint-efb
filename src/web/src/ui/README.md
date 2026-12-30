# The component library

The parts the pages are built from. A component gets everything by props and knows nothing of the app: no snapshot, no request, no address, no storage. It imports React, other files of `ui/` and `design-system/line/`; `boundary.test.ts` holds that. The looks are the styles in `design-system/line/components`: a component writes their classes and adds nothing to them.

## Adding a component

Nothing is listed anywhere: every file is found by its name, so two people can add components side by side. For a component `Example` of the group `base`:

| File | What it is |
|---|---|
| `ui/base/Example.tsx` | The component, a named export. Groups: `base`, `form`, `overlay`, `shell`, `line`, `weather`, `data` |
| `ui/base/Example.test.ts` | Its test. `part('base/Example')` loads it and `draw(...)` draws it, both from `src/testing/ui.ts` |
| `ui/gallery/scenes/Example.tsx` | Its scene: every state, with long text too |
| `gallery-shots/Example/` | Its pictures, made by the run below |

Its style and its words are in `design-system/line` already; the README there says how to change them. A helper that draws nothing goes into `ui/lib/`. The one exception is `lib/airports.tsx`: it puts the parts of a flight's two airports together (foot, city, weather, light under the line), so that the page and the gallery draw the same; it is no component of its own.

- A press takes `press`, its id, and writes it as `data-press`. A value takes `wire` and writes it as `data-v`.
- A state is an attribute (`aria-*`, `data-state`), and has a word, a shape or a thickness beside its colour.
- A value that changes a style goes through React's `style`. No text is put in as HTML.
- A component has no words of its own, labels for a screen reader included: they come by props. Only the scenes have sample texts.
- No product's name, also not in a comment or a scene. Invented data only: XEXA to XEXF, Example Air, XAMPLE1.

## What lies over the page

- Facts or a short list beside the button that opens them: `<Popover anchor={button} open={open} onClose={close} title="Fuel" close="Close">...</Popover>`. At phone width it is a `BottomSheet` by itself. A list to choose from is a `SelectBox`, a question a `Dialog`, things to do a `Menu` in a narrow `Popover`.
- `overlay/useOverlay.ts` does the rest for all of them: the top layer, the focus, Escape for the uppermost only, the wheel. `overlay/layer.ts` is the one file that puts something into the top layer.
- A caution on the page stays readable: panels and sheets go round a `Sentence` with the tone caution or failed.
- In a test look for it in `document`: it is drawn at the end of the page (`src/testing/over.ts`).
- A scene that opens something begins with a view where it is closed: the list of all scenes draws the first one.

## Charts

There is one way to draw a chart. `Chart` (`data/Chart.tsx`) is the frame: it measures the width, draws one SVG, and gives it its name, its table, its key, its empty words and, with `pick`, the finger, the mouse and the keys. A new chart writes functions of its data, outside of the component, and no measuring, movement or colour of its own. `gallery/scenes/Chart.tsx` is a whole one to copy; `data/TrendLine.tsx` one whose points are chosen.

| It gives | What it is |
|---|---|
| `label` | One sentence. One with a count in it is a function of the data that is shown, so a phone's ten are not called twenty |
| `data` | Plain data with its words, no functions. The same values in a new snapshot draw nothing |
| `draw(data, box)` | The shapes, in pixels. `box` holds the width, the height and the edges of the plot |
| `table(data)` | The same data in words. Not recorded says so there |
| `short(data)` | Under 560 px: the last ten, shorter names. Drawing, table and keys all take it |
| `under(data, box)` | What stands under the drawing and follows from its room, as the words that have none in it |
| `edges(data, width, height)` | The room for words beside the plot; `sideOf` gives what the words at the side need |

- Every mark, every line and both ends of a band stand at their value. A scale holds all of them; one that stays the same for every pilot shows what lies beyond it by a sign and in words. What would hide another thing is told by order, height or form, never by a place beside the true one.
- Where something stands comes from `lib/chart.ts`: `xAt` for a flight, `yAt` for a value, `shareOf` on a tape or a bar, `freeRoom` for words that must not touch.
- What is drawn comes from `data/Chart.tsx`: `Band`, `SideWords`, `FootWords`, `Line` (null is a gap, `quiet` to compare, `dash` for a second measure or an aim, `straight` for many points), `Dot`, `BestMark` over a point, and `Bar`. `GateMarks` of `data/GateDots.tsx` is a row of gates.
- `TrendLine` has three forms: the last flights as a line, every landing as dots, and scores. Its scale, the words at the side, the rows of gates and scores under it and its key come by props. A landing without the measure of the scale has `other`: it stands in its own row under the scale, never on it. A point with `sign` has that sign, at its true value.
- What stands around a `TrendLine` and counts its flights, as a heading, asks `useShown` (`lib/shown.ts`): it says which are shown in the width of its place.
- `ApproachLanes` lays the last approaches over each other, the newest first: height against the path and speed against each one's own touchdown speed. From ten approaches before the newest on they are one band, the usual: at each point without the highest and the lowest value, two of each from 20 values on (`usualOf`); its words come by `signs.band`. Fewer are lines. A lane without data is not drawn and says its `why`; without a touchdown speed there is no speed line. At each place where a line leaves its lane or comes back a triangle stands at the edge, and the farthest value of the newest and of those before is said under the drawing. `lib/approach.ts` has the figures, also those at a gate.
- `GateDots` has the last ten on a phone; with `whole` it keeps them all, where a heading or a sentence beside it counts them.
- `DayGrid` tells by the form of a square whether a day was flown, imported or both; a phone has the last 26 weeks, and `label` gets the count of what is shown. `TypeStrips` has a strip for each aircraft type with its own limit, `EveningLine` the pieces from Dispatch to off blocks. A piece of the evening without room for its word has it under the line.
- `EveningSteps` is a list with a bar for each step, not a chart: the page gives every place as a share of one scale, and a step without a bar can't be told. `AtcLanes` has a line for each flight from take-off to landing; the page gives its stretches from 0 to 1. Its three states differ by form, and its words name who was online, never a contact.
- `EveningSlip` is one evening under its plan. The page says which part is farthest from the plan (`farthest`), what stood out (`mark`) and what was pressed (`value`); the drawing asks `placesIn` for every minute and height, so what comes into it later stands on the same way. Where off blocks was planned before Dispatch was pressed the plan has no point for Dispatch, and `early` says so under the drawing. Its parts stand right under their place (`cellsOf` and `wordsOf` in `lib/slipBand.ts`); under 700 px of its own width their words are a list.
- What the air was like stands in its `stream`: `WindStream` (`weather/`) draws the wind along the line, `WindRound` that of the minute the aircraft stands at. Width, length, speed and direction come from the knots by `halfOf` and `longOf` alone. Where nothing is known the band is open, and nothing runs past its end.
- One wind over a place is `Air`, turned by `blowsTo` in all three: the round picture and `WindRose` have the way up, `RunwayView` has it to the right. In `WindRose` a landing stands where its wind came from, along its own runway, and only the chosen one has streaks.
- `UsualStrip` is a row for each value of a flight and measures nothing: its places are in percent. The page says what is usual and what is outside of it; under ten values it draws ticks alone, whatever the page says. The scale holds the usual and what lies within three times its width on each side (`ordinary` in `lib/chart.ts`); a value beyond it, also that of this flight, is a triangle at the end, with its true value in words. The usual is never drawn narrower than it is thick, 8 px around its true middle, so that a slim one is seen on both sides of the mark. `TwoCounts` writes its count from the numbers of its bar.
- `PlanSpread` and `RunwayView` ask `placesIn` for every place, so a press or the wind that comes into them later stands on the same way. `RunwayView` works out by itself how much larger sideways is drawn, and says it under every drawing. Its scale is fixed: a landing beyond it is a triangle at the edge, with its true place in words. Under a row or a drawing nothing says what has no point: a page says of `PlanSpread` that the last flight, and of `RunwayView` how many landings, can't be told.
- `WayLines` draws one measure along a way twice, told and met. Its scale goes as far to both sides, in whole tens, and a point that was not passed is a gap.
- `PointField` puts two values of each flight against each other, from 0. Its scale grows with the values up to `most`; beyond that a point is a triangle at the edge. One without its second value stands in a row under the drawing. It and `RunwayView` name three points beyond the drawing at most, then their count.
- `FigureTable` is a table where its columns have room (`least`), else a list with each figure under the name of its column: no table is ever wider than its place.
- `Stamps` is a list with the city drawings that are in the page already, not a chart; it shows all it gets, home too.
- `Bars` takes `rows`, or `columns` over time: plain, stacked by `series` (at most four), with a `line` over them, one of them `marked`. A column of 0 is a thin mark; null is a small point.
- With `onOpen` a click of the mouse opens the flight it shows, and a second tap of a finger the one the first tap chose, as Enter does. A drag and the mouse on its way only choose.
- A page lets a pilot pick from `RunwayView`, `GateDots` and the columns of `Bars` with `pick` (`Picked`), from `DayGrid` with `way` or `onOpen`, from `TrendLine` with `open`. Then only a press picks, never the mouse on its way; the nearest is taken. Of several on one place it is the picked one, else the latest; a tap on the picked one goes to the one underneath, and the words say so and how many lie there. Points that touch in a chain are one group; they lie "on this place" only where their values are equal, else they are "drawn on this spot". The words of the picked one and the way on stand right under the drawing: `open` for a flight, `way` for the flights behind a day, an hour or a month. A second press on one that lies alone opens it. The drawing is one stop, all four arrows, Home and End move, and it is never lower than 44 px. In `RunwayView` the line goes from the newest landing to the picked one. All of it is `pressed` in the `pick` of `Chart`; without it a chart is as it was. `gallery/scenes/Picked.tsx` has them all.
- `signs` as a function of the data names only what is drawn, on a phone too.
- A drawing that is turned, as the globe (`data/Globe.tsx`), takes `turn` instead of `pick`: it is one stop with its own keys, its sentence and what lies in its corner. A sign that only one chart has brings its own drawing in `signs`, as `{ drawn: ... }`.
- `Globe` draws what `lib/globe.ts` says for a view; its land is `lib/worldMap.ts`, drawn by hand, and there is no other. A press chooses an airport and turns it to the middle; the page counts `asked` up with each press on a row of its list, so that a chosen one comes back too. It never turns by itself. Frames are asked for in `line/lineClock.ts` only: `onceAFrame` for a finger.
- Only the chart colours. In the band a point is filled, not in it hollow in the same colour, not recorded small and muted, the newest one white. Never amber or red.
- A line draws itself once when its chart enters. That is in the style; nothing else moves. Less movement, by Windows or by the setting, stands on the root as `data-wl-motion="still"`, as for every part.
- A word from a flight is a text of React, in the SVG and in the table.
- In the scene, `check()` starts with `apart()` of `gallery/apart.ts`: no word outside, no two on each other.
- `TwoHeights` has one scale for both flights, given by the page: minutes to the landing along, feet up. The other flight is dotted and thinner, so the two are told apart without colour. `gap` and a height that is not known break the line.

`ProfileChart` has its own frame, as it is read along and has its foot, but the same method: pixels, and drawn again only for new data or a new width. The reading lies over the drawing.

## Scenes

A scene's default export draws it. A file named like a component shows that component; any other name, as `themes/cruise.tsx`, is a whole page. `gallery/scene.ts` holds what a scene may say beside that: `views` for several pictures, `sizes` for more window sizes, `keys` pressed before the picture, `kept` for the sizes whose pictures are kept where they are large or alike, for all views or by the name of a view, `smooth` for the views that are only a sky and may show no band, `stillAlike` for a chart whose still picture is the same and not kept, `stillElsewhere` for a page whose moving part has its still picture in a scene of its own, and `check()`, which measures the drawn scene and gives a sentence for each thing that is wrong. `scenes/Button.tsx` uses most of it. `State` puts a name over one state. A scene that needs a layout of its own imports its own `.css` beside it.

To look at them: `npm run dev`, then `/gallery.html`. `?scene=Button&view=long&theme=light&still` shows one.

### The pages

A scene of a page or a stage draws the values the page itself works out. They stand in `design-system/line/scenes`, written and compared by the tests of the pages (`UPDATE_SCENES=1` writes them), so the gallery can't show what the page doesn't. A scene with values of its own fails in `themes.test.ts`, and so does a stage or a page without a scene.

### The theme set

`gallery/scenes/themes/` draws whole pages under other skies: the stages of a flight, Flows, Logbook and Settings, each at sunset (`low`), by `day` and at `night`. Every theme is looked at on them before it ships.

- Each is the page's own scene inside `UnderSky` (`gallery/skies.tsx`), which puts the sky behind it. A theme scene has no content of its own.
- `readable()` (`gallery/readable.ts`) measures every word against what is behind it: its own ground, or the sky at its height with a picture under it. Under 4.5 to 1 is a fault. It does not count what is drawn behind a word: clouds, rain, a city, the line, a chart. Those are looked at in the pictures.
- Kept is the sunset at 1280 x 800 and 390 x 844 in every theme. The rest is measured in every run and not kept: it shows nothing new.
- `Theme` shows the theme itself: every colour with its job (`gallery/jobs.ts`), the drawings, the charts and the text styles.
- A new theme goes into `tokens.css` and into the run; the test then asks for its pictures.

### Under the mouse, a finger and the keyboard

`Reached` draws every control as it looks under the mouse (`hover`), pressed and with the focus, unless the control's own scene already gets there by a key. `gallery/reached.ts` puts the rule for the state beside each `:hover`, `:active` and `:focus-visible` rule of the styles, so nothing is copied by hand. A control without such a view fails in `themes.test.ts`, and a view that looks the same as at rest fails in the run.

## Pictures

```powershell
npm run test:gallery -- Example            # only this scene, some seconds
npm run test:gallery -- Example --update   # keeps its new pictures
npm run test:gallery                       # every scene
```

Every scene is drawn at 1280 x 800, 1024 x 768, 1392 x 814, 800 x 1280 and 390 x 844, in Dark and Light, moving and still. The run fails when

- a picture is not the kept one: the kept, the new and the difference are written to a folder it names,
- the page is higher or wider than the window,
- a button, a link, a field or another control is smaller than 44 px, a sign is not in the sprite, or a whole page has two filled buttons,
- something moves in still mode, or the scene's own `check()` finds something.

What repeats is stopped at one moment for its picture. A still picture is kept only where it is another one than the moving one. Look at a new picture before you commit it: the run only sees that it changed.

The run starts nothing of wayPoint, uses a free port and a new browser profile, and keeps nothing but the pictures, so several runs can go on side by side.
