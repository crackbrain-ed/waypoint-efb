// The climb: the level, how fast it goes up, and how long to the top of climb.
import type { Snapshot } from '../state.ts';
import { durationText } from '../wire/format.ts';
import { live } from '../wire/select.ts';
import { drawingOf, NO_LEVEL } from './drawing.ts';
import { airPlace, DOWN, gateAt } from './linePlace.ts';
import type { StageDrawing } from './model.ts';
import { airList, flaps } from './more.ts';
import type { StageSentence } from './sentence.ts';
import { airspeed, fuel, groundSpeed, landing, level, placedNow, verticalSpeed, wind, type Page } from './values.ts';

/** From where the aircraft is on the route; an old place counts nothing down. */
function topOfClimb(s: Snapshot, page: Page): StageSentence | null {
  const minutes = live.topOfClimbMinutes(s);
  if (minutes == null || placedNow(s, page).state !== 'ok') return null;
  return { tone: 'plain', icon: 'stage-climb', text: `Top of climb in ${minutes < 1 ? 'under 1 min' : durationText(minutes * 60000)}.` };
}

export function climb(s: Snapshot, page: Page): StageDrawing {
  const place = airPlace(s, page, 'climb');
  return drawingOf(s, page, {
    says: [topOfClimb(s, page)], list: airList(s, page, 'Climb', { more: flaps(s, page, true) }), none: NO_LEVEL,
    values: [level(s, page), airspeed(s, page), groundSpeed(s, page), wind(s, page), verticalSpeed(s, page, 'Climb rate'), fuel(s, page), landing(s, page)],
    // After a go-around it climbs near the end of the line.
    place, shape: { camera: place.at > gateAt.toc ? DOWN : [-0.2, 6], points: 'distance', along: live.track(s) ?? null },
  });
}
