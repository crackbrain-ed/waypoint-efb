# Line: the design system of wayPoint EFB

One line carries the flight. Everything else is type, space and one sky. It is the only style the page has.

**See it:** the gallery is built from the real components: `npm run dev` in `src/web`, then `/gallery.html`. It has a scene for every component in its states, for every stage of a flight and for every page. `src/web/src/ui/README.md` says how it grows. `COMPONENTS.md` says in words what each component is for and which states it has. How Line came to be, and what became of the rules before it, is in `history.md`.

## Files

| File | What it holds |
|---|---|
| `line.css` | The one entry: declares the layers, imports the rest |
| `tokens.css`, `sky.json` | Every raw value: Dark, Light, sizes, type, movement; the sky by the sun's height |
| `base.css`, `fonts.css` | The reset under `.wl-root`; the two faces of B612, regular and bold |
| `fonts/` | The makers' own font files, unchanged, with their licence (`OFL.txt`) and their source, sizes and SHA-256 (`SOURCE.md`) |
| `components/*.css` | One file per component |
| `pages/*.css` | Where things stand on a page, nothing else |
| `icons/*.svg`, `icons.js` | One file per icon, most of them after Lucide (`THIRD-PARTY-NOTICES.md`); the sprite is generated |
| `landmarks.json`, `land.json` | The landmark of each city drawing; the globe's outlines, wayPoint's own, drawn by hand: the same as in `src/web/src/ui/lib/worldMap.ts` |
| `theme-rules.json`, `tablet-rules.json` | The rules by number, TH1 to TH14 for the themes and TR1 to TR6 and TR10 to TR12 for the tablet, and the limits the checks read |
| `honest-rules.json` | The rules about cautions, failed states and honest values, HV1 to HV22, each with the tests that hold it |
| `descriptions.json`, `COMPONENTS.md` | The words for every component, screen and text style; the JSON is the one source |
| `wording.md` | How wayPoint speaks: a pattern for every kind of text, its limits, one word for one thing, and what stands there when a value can't be read. The tests read its tables |
| `copy/` | The copy inventory: every sentence of the program's pages, one file for each stage, each page and each source beside them. `wording.md` says how to add one |
| `scenes/` | The data the page scenes of the gallery are drawn from. The tests of the pages write it and compare it, so a scene shows what the page draws |
| `history.md` | What the rounds before Line decided, and what became of it |
| `tools/` | The checks, and what writes the generated files |

## Rules

1. **Layers:** tokens, base, components, pages. A later layer wins, never weight.
2. **Names:** a class starts with `wl-` and its file's name: block, `__part`, `--kind`. A state is an attribute (`aria-*`, `data-state`), so the word a screen reader hears and the look can't differ.
3. **Values:** a component uses tokens only. Colours are named by meaning, never by hue.
4. **A component knows only itself.** The space between two is the parent's.
5. **Colour has a job.** Accent: what wayPoint does and where you are. Amber: look at this. Red: failed. Green: online. "Your turn" has no hue. Every state also has a word, a shape or a thickness.
6. **No boxes.** Controls and overlays may have a frame; a stage, a value, a step and a sector may not. There is no card.
7. **One sky** behind everything, coloured by the sun's real height. It is the only colour gradient. No glow, glass, pill, ring for a score, or sparkle.
8. **Each value once.** What is missing is not drawn, or says so in two words. What is old is muted.
9. **No control that cycles.** Two or three choices stand side by side (`choice`); more open a list (`select-box`).
10. **Movement** happens once and ends, or runs only while wayPoint works (`data-work="on"`). The weather's movement needs `data-move="on"`; without it the whole picture stands, fully seen. A change takes its time from `--wl-motion-short`, `mid` or `long`, which are 0 in still mode; a repeating movement has its own still rule. From one stage of the flight to the next all moves as one, on the curve and the clock of `src/ui/line/move.ts`. With `data-wl-motion="still"` nothing moves and the picture is complete.
11. **Touch:** 44 px for every press, 48 px for main buttons on a phone. Nothing appears only by hovering.
12. **Type:** one typeface, B612, regular and bold, for everything: text, codes, times, figures and the METAR. No monospace face, not even as a fallback. Only in the named styles of `tokens.css` (`--wl-type-*`), never under 13 px. A strong style is its plain twin at the same size. Figures have equal width. No capitals by style, codes too: the page turns them into capitals. `COMPONENTS.md` shows every style, its use and what not to do.

## Cautions, failures and honest values

These rules may not get lost with a change. Each stands in `honest-rules.json` as HV1 to HV22 with the tests that hold it, and `src/web/src/honestRules.test.ts` fails when a rule, or one of its tests, is gone or is skipped. In short:

- **Failures and cautions.** Red is for what failed and for nothing else. No state is told by colour alone. The most urgent thing is said first and nothing covers it. A failed step says why and never looks as if it were at work.
- **Presses.** What is asked has a press. Going on without a step says what will not happen. An answer that ends or removes something is never the filled one.
- **Values.** A value of the plan says "plan". An old one keeps its figure, is muted and says its age. One that can't be read has its short sign, never a figure. What was not recorded is never a zero, a gap is never drawn as flown, and nothing unseen is told as a fact.

To change one, change its row and its test together. A new one gets the next number, and `COUNT` in the test goes up with it.

## Limits

| What | Limit | Held by |
|---|---|---|
| All styles of Line | 215 KB | `check-line.mjs` |
| Smallest text | 13 px | `check-line.mjs` |
| Contrast of words, and of marks | 4.5 and 3 to 1, in both themes and at every height of the sun | `check-tokens.mjs` |
| Press area | 44 px; 48 px for main buttons on a phone | the gallery run for 44, the style of the button for 48 |
| Filled buttons on a page | one | the gallery run, `stage/model.test.ts` |
| Shadow | one tone, 12 px | `check-line.mjs` |
| Corners | 4 or 8 px; round only for what is a round thing | `check-line.mjs` |

## Checks

What is run, from `src/web`:

| Command | What it looks at |
|---|---|
| `npm test` | The rules, the colours, the words, the icons, every component and page |
| `npm run test:gallery -- Example` | The pictures of one scene, in Dark and Light, moving and still, at five sizes, and with nothing named all of them |
| `npm run test:align` | The lines everything stands on, below; `node scripts/align.mjs example` measures only that scene |
| `npm run test:line` | The pictures of the page scenes against the built program |
| `npm run test:behind` | Words over the pilot's own picture |
| `npm run build` | What the tablet's older browser can't do |

The two checks of this folder by themselves:

```powershell
node design-system/line/tools/check-tokens.mjs
```

Contrast of every pair in both themes and at every whole degree of sun height, also of words on the drawn weather and cities, states that stay apart for red-weak and green-weak sight, no purple, a gentle sky.

```powershell
node design-system/line/tools/check-line.mjs
```

The rules above that a machine can see, the tablet rules, and the size (limit 215 KB). The rules are in `tools/rules.mjs`. Before it says yes the guard tries itself: `tools/planted.mjs` holds an offence of every kind, each is planted into a copy of the real files in memory, and one that is not caught fails the check. A new rule needs its planted offence.

Every unit is refused outside `tokens.css`, `fr` and `%` too. What may stay stands in `theme-rules.json` under `values`, `units` and `widths`, each with the components it is for and the reason; one that nobody uses any more fails the check.

`npm test` in `src/web` runs both, and the two below with `--check`.

`src/web/src/sky.ts` is the sky as the page uses it: the colours at a height of the sun, or none when the height isn't known. Its test holds the same limits as `check-tokens.mjs`, also for two different lights side by side. After a change of `tokens.css` or `sky.json` look at the gallery's scene `Theme`: every colour with its job, the text styles, the colours of the charts.

After changing an icon run `node design-system/line/tools/icons.mjs`. After `descriptions.json` run `node design-system/line/tools/descriptions.mjs`, which writes them into `COMPONENTS.md`; with `--check` it only compares.

## Alignment

The parts of every page stand on the same lines. Each has its token; a page never has a number of its own for one.

| Line | PC, 1161 and wider | PC, narrower | Tablet upright | Phone | Token |
|---|---|---|---|---|---|
| Left edge: header, large figure, sentence, boxes, notes, the first ring of the line, the first airport | 128 | 116 | 116 | 18 | `--wl-size-rail` + `--wl-space-page` |
| Right edge: clock, ATC, the last stop's words, the second airport's block, and the presses for the whole flight ("Dispatch", "Stop Dispatch", "Step away", "Fly on from here") with the button of a step of Dispatch. What is asked has its presses under its sentence, and what stops a countdown stands right after it. After landing the edge has no press while a question is open. One button on the page is filled: the pilot's next step | width - 40 | width - 28 | 772 | 372 | `--wl-space-page` |
| Width of what is read: lists, texts, forms | 900 | 900 | all | all | `--wl-size-read` |
| From a sign to its words | 34 | 34 | 34 | 34 | `--wl-size-icon` + `--wl-space-3` |
| From one small value to the next | 152 | 134 | 134 | a third | `--wl-size-step` |
| The second airport, and in flight the times of the one that is shown | width - 358 | width - 346 | width - 346 | | `--wl-size-axis` |

- Text stands on a line by its ink. A large figure or capital has air of its own before it, so `atEdge` in `src/web/src/ui/lib/letters.ts` takes it off.
- A ring around a sign turns around the sign's place and sticks out of it at both sides.
- Labels of a row share a baseline, also in a box; the network switch beside the boxes is one of them.
- The press at the right stands on the middle of the big word. On a phone a lone link, or a row of links, starts at the left edge.
- Notes under the boxes are one line of text apart. The press of a link in one is 44 px high all the same and reaches over the air around it.
- The first start stands in the middle of the page, 750 wide; its first and last stop end at its edges.
- The small words of a chart begin at its left edge: the word of its band, the names of its rows and the first sign of its key. The figures of a scale end beside the drawing. The last day ends at its right edge.
- The presses of a list in a panel stay in sight while its rows scroll.
- From one block to the next there is a step of `--wl-space-*`.
- What is longer than its place moves the next one on, or takes a second line. Nothing is cut off for a line.

A part that ends at an edge or shares a baseline says so with `data-align`: `left`, `right`, `label`, `lead` or `note`, a fixed word and never a value. `npm run test:align` in `src/web` measures them in every page scene at six sizes, Dark and Light. In the pages that are read it also takes every text, sign and box: what begins or ends within 16 px of an edge of its column has to do it on the edge. `src/web/src/ui/alignRules.test.ts` reads the page styles for distances and columns that are on no line.

## Adding a component

Write its words in `descriptions.json` first: what it is, its use, its states, where it stands. Then its file in `components/`, its line in `line.css`, the checks. Then the component itself, its test and its scene, which is pictured in Dark, Light, still and at every check size: `src/web/src/ui/README.md`.

## What movement may cost

The page runs beside the sim. The budget, as a share of one processor core for the page's process with the window shown: 3 % in cruise with nothing moving, 8 % with the weather moving, 30 % and 30 frames a second while something is at work or glides. No frame is asked for at rest.

- **In steps.** What repeats goes in `steps(n)`: 30 a second at the most, 10 for what drifts. Between two steps the browser draws nothing. Every stop of its keyframes holds the same properties and lies equally far from the next; what needs other stops is a second animation. `src/web/src/lineCost.test.ts` counts it from the styles, `inStep` in `lineClock.ts` puts all of them into the same frames.
- **The weather** moves only while the window is shown and in front, by `document.visibilityState` and `document.hasFocus()`. Behind another window the whole picture stands, as in still mode: nothing is paused, as it could stop where it is not seen. In one picture at most 4 parts move, however many shapes they hold: the clouds, the fog, and two halves of the rain or snow. In one sky at most 12 arrows.
- **The ladder** (`LADDER` in `lineClock.ts`). Frames that take over 40 ms for 5 seconds take one step: the weather stands; what moves at work stands (`data-wl-motion="quiet"`); figures change without rolling (`"plain"`); the camera jumps; the aircraft jumps; the sky is the flat ground. It goes back up only with another flight, or when the pilot sets Movement to Full again. Movement: Less is still mode: all but the last.

`npm run test:cost` plays the scenes in a browser, `npm run test:cost-window` in the program's own window.

## Signs and drawings

`icons.js` holds one sprite. `wl-i-<name>` is a sign of `icons/`: the page's own signs, the services, the stages of a flight, the weather, the stations of ATC and the wind arrow, which points up until the page turns it. `wl-app-<id>` is an app's sign from `../app-icons`. No name is shared with `../icons.js`, so both can be in one page. Every sign is an outline in the colour of the text beside it; an app has no colour of its own.

A sign's file holds plain shapes only. `tools/icons.mjs` refuses a script, an event, an address, a style and a colour, and the names of `bannedIcons` in `theme-rules.json`. The sprite is hidden by an attribute, because the tablet's page allows no inline style.

Taken over as they are, where they are: the aircraft (`../wallpapers/aircraft`), the wallpapers and what puts them together (`../wallpapers`), the cities and the airfield (`../skylines.js`), the app icons (`../app-icons`) and the brand marks (`../brand`). A new drawing in `../skylines.js` needs its point in `landmarks.json`.

## The start picture

What shows while wayPoint starts is not a component of Line: it must be on screen before any style or script of the page. Its markup stands in `src/web/index.html` between two comments, its style in `src/web/public/start.css`, the choice before the first paint in `public/start.js` and its end in `src/web/src/startPicture.ts`. It uses no class and no token of this folder. Its few colours are written out, and `startPicture.test.ts` holds them against `tokens.css` and its grounds against the program's window. Its words are in B612: the head asks for the two files of `fonts/` before the styles, at the address the page's own faces use, so nothing loads twice and no word changes its typeface. The gallery takes the markup from `index.html`, never a copy. The tablet's version has none. `npm run test:start` looks at it in a browser.

On the PC the program shows the same picture in a small window of its own, before there is a page (`src/WayPoint.App/SplashDrawing.cs` and `Splash.cs`), so `start.js` keeps this one away in the program's window. A change of a point, a word, a time or a colour here is one there too: `SplashDrawingTests` reads `index.html` and `start.css` and fails when the two differ.

## Behaviour

Focus, keys, placing and the live line belong to the React components in `src/web/src/ui`. This folder holds only the looks.
