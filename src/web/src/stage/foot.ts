// The foot of a stage: which airport stands there when there is room for one alone, how strong its city is, and where its weather is drawn.
import type { ScreenStage } from '../flightScreen.ts';
import type { Snapshot } from '../state.ts';
import { headOf } from './head.ts';
import { heightAt, isDark, type Ends } from './light.ts';
import { gateAt, type LineModel } from './linePlace.ts';
import { live } from '../wire/select.ts';
import { airportAt, type AirportView } from './weather.ts';

export interface FootAirport extends AirportView {
  /** The one that shows where only one has room: the departure until take-off, then the arrival. */
  first: boolean;
  /** Before off blocks the departure's city stands behind it, and the arrival's comes back with the taxi in. */
  city: 'bright' | 'off';
  /** Where on the line its weather is drawn; null: behind the foot. */
  onLine: number | null;
}

const ms = (at: string | null | undefined) => { const t = at ? Date.parse(at) : NaN; return Number.isNaN(t) ? null : t; };
export function footOf(s: Snapshot, stage: ScreenStage, line: LineModel, ends: Ends, names: { from: string | null; to: string | null }, lost = false): FootAirport[] {
  const { from, to } = headOf(s), onGround = stage === 'prepare' || stage === 'taxiOut', now = ms(live.now(s));
  const left = airportAt(s, 'from', from, names.from, isDark(heightAt(s, ends.from, stage === 'prepare' ? ms(live.planOffBlocks(s)) ?? now : now)), lost);
  const right = airportAt(s, 'to', to, names.to, isDark(heightAt(s, ends.to, stage === 'taxiIn' ? now : ms(live.landingAbout(s)) ?? ms(live.planLanding(s)))), lost);
  const one = (view: AirportView | null, first: boolean, gate: number, parked: boolean): FootAirport[] => (view ? [{
    ...view, first, city: parked ? 'bright' : 'off', onLine: parked ? null : gate, picture: parked || (gate >= line.camera.from && gate <= line.camera.to) ? view.picture : {},
  }] : []);
  return [...one(left, onGround || !right, gateAt.to, stage === 'prepare'), ...one(right, !onGround || !left, gateAt.ld, stage === 'prepare' || stage === 'taxiIn')];
}
