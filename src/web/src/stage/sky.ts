// The one sky behind every page: which places and which times its light is taken from.
import type { Snapshot } from '../state.ts';
import { live } from '../wire/select.ts';
import { endsOf } from '../flightPage.ts';
import { heightAt, heightsAtStand, heightsInFlight, NO_LIGHT, sunMark, wayOf, nightAt, type Ends, type Heights, type SunAt } from './light.ts';
import { drawnAt, isOpen } from './fork.ts';
import type { LineModel } from './linePlace.ts';
import type { ScreenStage } from '../flightScreen.ts';
import type { LastPlace } from './values.ts';

export interface StageLight { heights: Heights; mark: SunAt | null; /** How many of the stars are there, 0 to 1. */ stars: number }

const allOver = (height: number | null): Heights => (height === null ? NO_LIGHT : [height, height, height]);
const now = (s: Snapshot) => Date.parse(live.now(s));

/** The light of a stage. Without the plan's places it is the light of the airport the aircraft stands at, and in the air none. */
export function lightOf(s: Snapshot, stage: ScreenStage, line: LineModel, ends: Ends): StageLight {
  // Where nobody can tell the stage the aircraft has no place, so there is no light of it either.
  if (stage === 'unknown') return { heights: NO_LIGHT, mark: null, stars: nightAt(null) };
  const way = wayOf(s, line);
  const heights = stage === 'prepare' ? heightsAtStand(s, ends) : way ? heightsInFlight(s, way, line.camera) : allOver(heightAt(s, stage === 'taxiOut' ? ends.from : stage === 'taxiIn' || live.goingTo(s) ? ends.to : null, now(s)));
  // By a time of the plan that can't hold any more nobody knows where the sun will be, nor on a branch whose end is open.
  const mark = way && !isOpen(line) && !line.nodes.some((n) => n.time?.passed) && !line.away && stage !== 'prepare' && !heights.includes(null) ? sunMark(s, way, line) : null;
  return { heights, mark: mark && { ...mark, at: drawnAt(line.fork)(mark.at) }, stars: nightAt(heights[1]) };
}

/** The airports whose places the sky of any page needs: of the open flight, else where the last one began. */
export const skyAirports = (s: Snapshot): { from: string | null; to: string | null } => {
  if (live.flightId(s)) return endsOf(s);
  return { from: live.recent(s)?.[0]?.from ?? null, to: null };
};
/** The sky of a page that shows no flight: now, at the last known place. That is the aircraft's on its route, else the departure's. */
export function skyElsewhere(s: Snapshot, ends: Ends, last: LastPlace | null, line: LineModel | null): Heights {
  const way = line && wayOf(s, line), at = last?.flight === live.flightId(s) ? last?.at : line?.aircraft.at;
  return allOver(heightAt(s, (way && at !== undefined ? way.spot(at) : null) ?? ends.from, now(s)));
}
