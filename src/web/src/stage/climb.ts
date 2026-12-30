// The climb: the level, how fast it goes up, and how long to the top of climb.
import type { Snapshot } from '../state.ts';
import { durationText } from '../wire/format.ts';
import { live } from '../wire/select.ts';
import { drawingOf, NO_LEVEL } from './drawing.ts';
import { airPlace, DOWN, gateAt } from './linePlace.ts';
import type { StageDrawing } from './model.ts';
import { airList, flaps } from './more.ts';
import { anotherRunway } from './runway.ts';
import type { StageSentence } from './sentence.ts';
import { airspeed, fuel, groundSpeed, landing, level, placedNow, reading, verticalSpeed, wind, type Page } from './values.ts';

/**
 * Back in the climb from the approach. The core's stages each stand once, by when they last began: held level or down again, the climb is
 * not the last one or does not come from the approach. A climb from higher up in the descent can be a step back to the cruise, and one
 * without its time was not seen to begin: then nothing is said.
 */
function goingAround(s: Snapshot): boolean {
  const [before, last] = (live.stages(s) ?? []).slice(-2);
  return before?.id === 'approach' && last?.id === 'climb' && last.at !== null;
}

/** Feet a minute from which it goes down, not just level. */
const DOWNWARD = -300;

/** From where the aircraft is on the route; an old place counts nothing down. */
function topOfClimb(s: Snapshot, page: Page): StageSentence | null {
  const minutes = live.topOfClimbMinutes(s);
  if (minutes == null || placedNow(s, page).state !== 'ok') return null;
  return { tone: 'plain', icon: 'stage-climb', text: `Top of climb in ${minutes < 1 ? 'under 1 min' : durationText(minutes * 60000)}.` };
}

export function climb(s: Snapshot, page: Page): StageDrawing {
  const place = airPlace(s, page, 'climb'), around = goingAround(s), rate = reading(live.verticalSpeed(s), page);
  // Down again in a short circuit the core still calls it the climb: then neither is said.
  const down = around && rate !== null && rate.n <= DOWNWARD, another = anotherRunway(s, 'from'), top = topOfClimb(s, page);
  return drawingOf(s, page, {
    says: [down ? null : around ? { tone: 'plain', icon: 'go-around', text: 'Going around.' } : !another ? top : top ? { ...top, second: another } : { tone: 'plain', icon: 'takeoff', text: another }], list: airList(s, page, 'Climb', { ahead: true, more: flaps(s, page, true) }), none: NO_LEVEL,
    // The plan's first cruise level is behind it then.
    values: [level(s, page, around), airspeed(s, page), groundSpeed(s, page), wind(s, page), verticalSpeed(s, page, 'Climb rate'), fuel(s, page), landing(s, page)],
    // After a go-around it climbs near the end of the line.
    place, shape: { camera: place.at > gateAt.toc ? DOWN : [-0.2, 7], points: 'distance', along: live.track(s) ?? null },
  });
}
