// Cruise: how far to go, the level and the speeds, the warning ahead, and the way to step away.
import type { Snapshot } from '../state.ts';
import { live } from '../wire/select.ts';
import { drawingOf, NO_LEVEL } from './drawing.ts';
import { airPlace } from './linePlace.ts';
import type { StageDrawing } from './model.ts';
import { airList } from './more.ts';
import { airspeed, fuel, groundSpeed, landing, level, toGo, wind, type Page } from './values.ts';

export const cruise = (s: Snapshot, page: Page): StageDrawing => drawingOf(s, page, {
  says: [], list: airList(s, page, 'Cruise', { cruise: true }), none: NO_LEVEL,
  values: [toGo(s, page), level(s, page), airspeed(s, page), groundSpeed(s, page), wind(s, page), fuel(s, page), landing(s, page)],
  place: airPlace(s, page, 'cruise'), shape: { camera: [4, 11.9], points: 'distance', along: live.track(s) ?? null },
});
