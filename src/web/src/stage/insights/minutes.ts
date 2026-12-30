// What was so at one minute of a flight, in words: under its evening, where the aircraft stands. What the recording does not hold is "not known".
import { PIECE_WORDS } from '../../insights.ts';
import { READ_AGAIN } from '../../phrases.ts';
import { REASON_WORDS } from '../../score.ts';
import type { AtcMoment, FlightMoments, Moment, MomentPhase } from '../../state.ts';
import { stageName } from '../../viewModel.ts';
import { NOT_KNOWN, formatNumber, formatTime } from '../../wire/format.ts';
import { alongText } from './flight.ts';
import { spanOf, STEPS, type PartId, type Slip } from './slip.ts';

export const minuteWords = { control: 'The minutes of this flight', reading: 'Reading the minutes of this flight', unread: "The minutes of this flight were not read.", again: READ_AGAIN, nothing: 'Nothing was recorded at this minute.' };

export interface Value { id: string; name: string; text: string; under?: string; air?: boolean }
/** `wind`: against the way flown, where it is known in the air and at the touchdown. */
export interface Now { values: Value[]; ground: boolean; says: string[]; words: string; wind: { along: number; across: number } | null }

const stageOf = ({ stage, step }: MomentPhase) => (step ? STEPS[step] ?? PIECE_WORDS.unknown : stage && stageName(stage)) ?? NOT_KNOWN;
const ATC: Record<NonNullable<AtcMoment['kind']>, string> = { centre: 'Centre', approach: 'Approach', tower: 'Tower' };
const atcOf = ({ state, name, callsign, kind }: AtcMoment): string =>
  ({ station: name ?? callsign ?? (kind && ATC[kind]) ?? NOT_KNOWN, noneSeen: 'none online', unknown: NOT_KNOWN, notKept: 'not kept' })[state];
const partsText = (along: number, across: number) => [along ? alongText(along) : null, across ? `${Math.abs(across)} kt from the ${across > 0 ? 'left' : 'right'}` : null].filter(Boolean).join(', ') || 'none';
function windOf({ wind, along, across, plan }: Moment): Pick<Value, 'text' | 'under'> {
  const under = plan === null ? 'what was told not known' : `told ${alongText(plan)}`;
  if (along === null || across === null) return wind === null ? { text: NOT_KNOWN, under } : { text: `${formatNumber(wind)} kt, from which side not known`, under };
  return { text: partsText(along, across), under };
}

/** The core rounds the minute of the stand to a tenth. */
const ROUNDED = 0.05;
/** The minutes after Dispatch the aircraft can stand at, with the row of each. `base`: the Dispatch. Before it, and after `end`, there is no place in the drawing. */
export function placesOf({ from, rows }: FlightMoments, { base, end }: { base: number; end: number | null }) {
  const shift = (Date.parse(from) - base) / 60_000;
  return rows.map((row) => ({ at: row.minute + shift, row })).filter(({ at }) => at >= 0 && (end === null || at <= end + ROUNDED + 1e-6)).map(({ at, row }) => ({ at: end === null ? at : Math.min(at, end), row }));
}
/** The first of them at or after a minute, else the last. */
export const standsAt = (all: readonly { at: number }[], minute: number) => { const found = all.findIndex(({ at }) => at >= minute); return found < 0 ? all.length - 1 : found; };
/** Where the aircraft stands, at a minute or in a pressed part: there in its last minute, so that its stage is that of the part. `now`: which of the places. */
export function standing(moments: Slip['moments'], places: readonly { at: number }[], to: number | PartId | 'stand' | null): { now: number; at: number | null } {
  const span = typeof to === 'string' ? spanOf(moments, to) : null, end = span ? Math.ceil(span.end) : typeof to === 'number' ? to : null;
  if (!places.length) return { now: -1, at: span && to !== 'stand' && end! - 1 >= span.from ? end! - 1 : end };
  const last = span ? places.reduce((found, { at }, i) => (at >= span.from && at < span.end ? i : found), -1) : -1, now = last < 0 ? standsAt(places, end ?? 0) : last;
  return { now, at: places[now].at };
}

/** While they are read, and where they can't be read, only the time is known. */
export const timeAt = (base: number, at: number): Value => ({ id: 'time', name: 'Time', text: formatTime(new Date(base + at * 60_000).toISOString()) });
export function nowOf(moments: FlightMoments, { row, at }: { row: Moment; at: number }, base: number): Now {
  const { height, ground, speed } = row, down = ground === true, { touchdown: { along, across }, marks } = moments;
  // The first minute after the wheels came down is that of the touchdown.
  const landed = down && along !== null && across !== null && marks.touchdown !== null && row.minute >= marks.touchdown && row.minute - marks.touchdown < moments.every;
  const wind = landed ? { along, across } : !down && row.along !== null && row.across !== null ? { along: row.along, across: row.across } : null;
  const values: Value[] = [
    timeAt(base, at), { id: 'stage', name: 'Stage', text: stageOf(moments.phases[row.phase] ?? { stage: null, step: null }) },
    { id: 'height', name: 'Height', air: true, ...(down ? { text: 'on the ground' } : height === null ? { text: NOT_KNOWN } : { text: `about ${formatNumber(Math.round(height / 100) * 100)} ft`, under: 'above sea level' }) },
    { id: 'speed', name: 'Over the ground', text: speed === null ? NOT_KNOWN : speed ? `${formatNumber(speed)} kt` : 'standing' },
    landed ? { id: 'wind', name: 'Wind', text: partsText(along, across), under: 'at the touchdown' } : { id: 'wind', name: 'Wind', air: true, ...(down ? { text: 'on the ground' } : windOf(row)) },
    { id: 'atc', name: 'ATC where you were', text: moments.atc[row.atc] ? atcOf(moments.atc[row.atc]) : NOT_KNOWN },
  ];
  const empty = height === null && ground === null && speed === null && row.wind === null;
  return {
    values, wind, ground: down, words: values.map((v) => `${v.name} ${v.text}${v.under ? `, ${v.under}` : ''}`).join('. '),
    says: [...(moments.reason ? [REASON_WORDS[moments.reason]] : empty ? [minuteWords.nothing] : []), ...(moments.every > 1 ? [`The values are ${moments.every} minutes apart.`] : [])],
  };
}
