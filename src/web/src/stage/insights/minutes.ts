// What was so at one minute of a flight, in words: under its evening, where the aircraft stands. What the recording does not hold is "can't tell".
import { PIECE_WORDS } from '../../insights.ts';
import { REASON_WORDS } from '../../score.ts';
import type { AtcMoment, FlightMoments, Moment, MomentPhase } from '../../state.ts';
import { stageName } from '../../viewModel.ts';
import { CANT_TELL, formatNumber, formatTime } from '../../wire/format.ts';
import { alongText } from './flight.ts';
import { STEPS } from './slip.ts';

export const minuteWords = { control: 'The minutes of this flight', reading: 'Reading the minutes of this flight…', unread: "The minutes of this flight can't be read now.", again: 'Try again', nothing: 'Nothing was recorded at this minute.' };

export interface Value { id: string; name: string; text: string; under?: string; air?: boolean }
export interface Now { values: Value[]; ground: boolean; says: string[]; words: string }

const stageOf = ({ stage, step }: MomentPhase) => (step ? STEPS[step] ?? PIECE_WORDS.unknown : stage && stageName(stage)) ?? CANT_TELL;
const ATC: Record<NonNullable<AtcMoment['kind']>, string> = { centre: 'Centre', approach: 'Approach', tower: 'Tower' };
const atcOf = ({ state, name, callsign, kind }: AtcMoment): string =>
  ({ station: name ?? callsign ?? (kind && ATC[kind]) ?? CANT_TELL, noneSeen: 'none seen', unknown: CANT_TELL, notKept: 'not kept' })[state];
function windOf({ wind, along, across, plan }: Moment): Pick<Value, 'text' | 'under'> {
  const under = plan === null ? 'what was told not known' : `told ${alongText(plan)}`;
  if (along === null || across === null) return wind === null ? { text: CANT_TELL, under } : { text: `${formatNumber(wind)} kt, from which side not known`, under };
  const parts = [along ? alongText(along) : null, across ? `${Math.abs(across)} kt from the ${across > 0 ? 'left' : 'right'}` : null].filter(Boolean);
  return { text: parts.join(', ') || 'none', under };
}

/** The minutes after Dispatch the aircraft can stand at, with the row of each. `base`: the Dispatch. Before it, and after `end`, there is no place in the drawing. */
export function placesOf({ from, rows }: FlightMoments, { base, end }: { base: number; end: number | null }) {
  const shift = (Date.parse(from) - base) / 60_000;
  return rows.map((row) => ({ at: row.minute + shift, row })).filter(({ at }) => at >= 0 && (end === null || at <= end));
}
/** The first of them at or after a minute, else the last. */
export const standsAt = (all: readonly { at: number }[], minute: number) => { const found = all.findIndex(({ at }) => at >= minute); return found < 0 ? all.length - 1 : found; };

/** While they are read, and where they can't be read, only the time is known. */
export const timeAt = (base: number, at: number): Value => ({ id: 'time', name: 'Time', text: formatTime(new Date(base + at * 60_000).toISOString()) });
export function nowOf(moments: FlightMoments, { row, at }: { row: Moment; at: number }, base: number): Now {
  const { height, ground, speed } = row, down = ground === true;
  const values: Value[] = [
    timeAt(base, at), { id: 'stage', name: 'Stage', text: stageOf(moments.phases[row.phase] ?? { stage: null, step: null }) },
    { id: 'height', name: 'Height', air: true, ...(down ? { text: 'on the ground' } : height === null ? { text: CANT_TELL } : { text: `about ${formatNumber(Math.round(height / 100) * 100)} ft`, under: 'above sea level' }) },
    { id: 'speed', name: 'Over the ground', text: speed === null ? CANT_TELL : speed ? `${formatNumber(speed)} kt` : 'standing' },
    { id: 'wind', name: 'Wind', air: true, ...(down ? { text: 'on the ground' } : windOf(row)) },
    { id: 'atc', name: 'ATC where you were', text: moments.atc[row.atc] ? atcOf(moments.atc[row.atc]) : CANT_TELL },
  ];
  const empty = height === null && ground === null && speed === null && row.wind === null;
  return {
    values, ground: down, words: values.map((v) => `${v.name} ${v.text}${v.under ? `, ${v.under}` : ''}`).join('. '),
    says: [...(moments.reason ? [REASON_WORDS[moments.reason]] : empty ? [minuteWords.nothing] : []), ...(moments.every > 1 ? [`The values are ${moments.every} minutes apart.`] : [])],
  };
}
