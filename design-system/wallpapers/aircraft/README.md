# Aircraft layer for the wallpapers

The wallpapers in the folder above are drawn with no aircraft. When the pilot books a flight, the booked type is laid into the scene's slot.

## Files

- `<type>.svg`: the aircraft from the side, nose to the right. `<type>-plan.svg`: the same aircraft from below.
- One colour (`currentColor`), no livery, no registration. Units are 0.1 m; the origin is mid-length on the fuselage centreline.
- The side view is a true projection from abeam and slightly below (12 degrees for jets, 8 for four-engine types), as an aircraft in the sky is seen, so the wing and the far engine show. High-wing turboprops are drawn from exactly abeam. `types.json` gives the angle per file as `below`.
- Each side view carries its landing gear in `<g id="gear" display="none">`. It is shown on approach only.
- `types.json`:
  - `aircraft`: per drawing the name, class, length in metres, whether it leaves a contrail, and per view the file and the engine exhaust points (in the drawing's units).
  - `icao`: ICAO type code to drawing. Close relatives share one (B739 uses the 737-800, A332 the A330-300).
  - `families`: patterns for every other code, tried in order, leading to a generic drawing. `fallback` is used when none matches.
- `../slots.json`: per scene, where the aircraft goes.

| Slot field | Meaning |
|---|---|
| `x`, `y` | Where the drawing's origin goes, in the scene's 1600 x 1000 units |
| `scale` | Pixels per metre for a 40 m aircraft. Other lengths are damped: `scale * sqrt(40 / length)` |
| `view` | `side` or `plan` |
| `heading` | As on a compass laid on the screen. Side view: 90 (nose right) or 270 (nose left). Plan: any |
| `phase`, `pitch`, `path` | The phase the scene shows, with the nose angle and the flight-path angle in degrees |
| `contrail` | Length in pixels; 0 where the scene is too low for one |
| `colour`, `trail` | The silhouette tone of the scene; the contrail colour (white when left out) |

## Placing an aircraft

`compose.mjs` does it; the steps are short enough to repeat in C# or TypeScript.

1. Type code to drawing: `icao`, else the first matching family, else `fallback`.
2. Attitude: the slot's own `pitch` and `path` for the slot's phase. For another phase: climb 10 and 6, cruise 2.5 and 0, approach 3 and -3.
3. Transform: `translate(x y)`, mirrored for heading 270, `rotate(-pitch)` for a side view or `rotate(heading - 90)` for a plan view, then the scale divided by 10.
4. Gear: remove the gear group, or on approach show it.
5. Contrail: only when the slot has a length, the phase is not approach and the aircraft leaves one. One soft line per exhaust point, starting half a length behind it and running back along the flight path (not the fuselage).
6. Put the result where the scene says `<!--aircraft-->`.

```js
import { compose } from './compose.mjs';
const svg = compose('summer-coast', 'B789');          // the slot's own phase
const low = compose('summer-coast', 'B789', 'approach');
```

## Changing or adding a type

The drawings come from small 3D models in `models.mjs` (measurements in metres). Edit or add a model, add its codes in `build.mjs`, then run `node build.mjs`. The scenes and `slots.json` come from `node make.mjs .` in the folder above.
