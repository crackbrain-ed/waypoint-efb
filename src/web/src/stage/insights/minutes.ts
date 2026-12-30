// What was so at one minute of a flight, in words: under its evening, where the aircraft stands. What the recording does not hold is "not known".
import { PIECE_WORDS } from '../../insights.ts';
import { READ_AGAIN } from '../../phrases.ts';
import { REASON_WORDS } from '../../score.ts';
import type { AtcMoment, FlightMoments, Moment, MomentPhase } from '../../state.ts';
import { stageName } from '../../viewModel.ts';
import { NOT_KNOWN, formatNumber, formatTime } from '../../wire/format.ts';
import { alongText } from './flight.ts';
import { MOMENT_NAMES, placeAt, spanOf, STEPS, type Place, type Slip, type Stop } from './slip.ts';

export const minuteWords = { control: 'The minutes of this flight', reading: 'Reading the minutes of this flight', unread: "The minutes of this flight were not read.", again: READ_AGAIN, nothing: 'Nothing was recorded at this minute.' };

export interface Value { id: string; name: string; text: string; under?: string; air?: boolean }
/** `wind`: against the way flown, where it is known in the air and at the touchdown. */
export interface Now { values: Value[]; says: string[]; words: string; wind: { along: number; across: number } | null }

/** Which of the five moments a row with a name is. */
const MOMENT: Record<NonNullable<Moment['name']>, number> = { offBlocks: 1, takeOff: 2, touchdown: 3, onStand: 4 };
const stageOf = ({ stage, step }: MomentPhase) => (step ? STEPS[step] ?? PIECE_WORDS.unknown : stage && stageName(stage)) ?? NOT_KNOWN;
const ATC: Record<NonNullable<AtcMoment['kind']>, string> = { centre: 'Centre', approach: 'Approach', tower: 'Tower' };
const atcOf = ({ state, name, callsign, kind }: AtcMoment): string =>
  ({ station: name ?? callsign ?? (kind && ATC[kind]) ?? NOT_KNOWN, noneSeen: 'none online', unknown: NOT_KNOWN, notKept: 'not recorded' })[state];
const partsText = (along: number, across: number) => [along ? alongText(along) : null, across ? `${Math.abs(across)} kt from the ${across > 0 ? 'left' : 'right'}` : null].filter(Boolean).join(', ') || 'none';
function windOf({ wind, along, across, plan }: Moment): Pick<Value, 'text' | 'under'> {
  const under = plan === null ? 'what was told not known' : `told ${alongText(plan)}`;
  if (along === null || across === null) return wind === null ? { text: NOT_KNOWN, under } : { text: `${formatNumber(wind)} kt, from which side not known`, under };
  return { text: partsText(along, across), under };
}

/** The core rounds the minute of a moment and of the end to a tenth. */
const ROUNDED = 0.05, tenth = (minute: number) => Math.round(minute * 10) / 10;
/** A row of the flight at its place in the drawing. */
export interface RowPlace extends Place { row: Moment }
type Times = Pick<Slip, 'moments' | 'base' | 'end'>;
/** Where the aircraft can stand: every row between Dispatch and the end, which has places in the drawing. */
export function placesOf({ from, rows }: FlightMoments, { moments, base, end }: Times): RowPlace[] {
  const shift = (Date.parse(from) - base) / 60_000, near = ROUNDED + 1e-6;
  const all = rows.map((row) => { const at = row.minute + shift, own = row.name ? moments[MOMENT[row.name]].flown : null; return { at: own !== null && Math.abs(own - at) <= near ? own : at, row }; }).filter(({ at }) => at >= 0 && (end === null || at <= end + near));
  // The wheels are on the ground at each of the moments: the first reading in the air is the take-off.
  return all.map(({ at, row }, i) => ({ ...placeAt(moments, end !== null && i === all.length - 1 && at > end - near ? end : at, row.name ? true : row.ground), row }));
}
/** Every whole minute, the end and the moments, as the rows will be. */
function untold({ moments, end }: Times): Place[] {
  const last = end ?? Math.max(0, ...moments.map((m) => m.flown ?? 0));
  const all = new Map([...Array.from({ length: Math.ceil(last) }, (_, at) => at), last].map((at) => [tenth(at), placeAt(moments, at)]));
  for (const { flown } of moments) if (flown !== null && flown >= 0 && flown <= last) all.set(tenth(flown), placeAt(moments, flown, true));
  return [...all.values()].sort((a, b) => a.at - b.at);
}
/** The one place the aircraft stands at: the nearest to a minute, or the middle one of a part. A moment or a part without a place of its own is stood for by the first after it, or after its beginning. `now`: which of the places, -1 while there are none. */
export function standing(times: Times, places: readonly RowPlace[], to: Stop | null): { now: number; place: Place | null } {
  const all: readonly Place[] = places.length ? places : untold(times), span = typeof to === 'string' ? spanOf(times.moments, to) : null, start = typeof to === 'number' ? to : span?.from ?? null;
  if (start === null && !places.length) return { now: -1, place: null };
  const near = span ? (span.from + span.end) / 2 : start, among = span ? all.filter(({ part }) => part === to) : start === null || times.moments.some(({ flown }) => flown === start) ? [] : all;
  const nearest = among.reduce<Place | null>((best, one) => (best && Math.abs(best.at - near!) < Math.abs(one.at - near!) ? best : one), null);
  const place = nearest ?? all.find(({ at }) => at >= (start ?? 0)) ?? all.at(-1)!;
  return { now: places.length ? all.indexOf(place) : -1, place };
}

/** While they are read, and where they can't be read, only the time is known. */
export const timeAt = (base: number, at: number): Value => ({ id: 'time', name: 'Time', text: formatTime(new Date(base + at * 60_000).toISOString()) });
export function nowOf(moments: FlightMoments, { row, at, ground }: RowPlace, base: number): Now {
  const { height, speed } = row, down = ground === true, { touchdown: { along, across }, marks } = moments;
  // Without a row of the touchdown the first one after it stands in.
  const touchdown = moments.rows.some((r) => r.name === 'touchdown') ? row.name === 'touchdown' : marks.touchdown !== null && row.minute >= marks.touchdown && row.minute - marks.touchdown < moments.every;
  const landed = down && along !== null && across !== null && touchdown;
  const wind = landed ? { along, across } : !down && row.along !== null && row.across !== null ? { along: row.along, across: row.across } : null;
  const values: Value[] = [
    timeAt(base, at), { id: 'stage', name: 'Stage', text: row.name ? MOMENT_NAMES[MOMENT[row.name]] : stageOf(moments.phases[row.phase] ?? { stage: null, step: null }) },
    { id: 'height', name: 'Height', air: true, ...(down ? { text: 'on the ground' } : height === null ? { text: NOT_KNOWN } : { text: `about ${formatNumber(Math.round(height / 100) * 100)} ft`, under: 'above sea level' }) },
    { id: 'speed', name: 'Over the ground', text: speed === null ? NOT_KNOWN : speed ? `${formatNumber(speed)} kt` : 'standing' },
    landed ? { id: 'wind', name: 'Wind', text: partsText(along, across), under: 'at the touchdown' } : { id: 'wind', name: 'Wind', air: true, ...(down ? { text: 'on the ground' } : windOf(row)) },
    { id: 'atc', name: 'ATC where you were', text: moments.atc[row.atc] ? atcOf(moments.atc[row.atc]) : NOT_KNOWN },
  ];
  const empty = height === null && row.ground === null && speed === null && row.wind === null;
  return {
    values, wind, words: values.map((v) => `${v.name} ${v.text}${v.under ? `, ${v.under}` : ''}`).join('. '),
    says: [...(moments.reason ? [REASON_WORDS[moments.reason]] : empty ? [minuteWords.nothing] : []), ...(moments.every > 1 ? [`The values are ${moments.every} minutes apart.`] : [])],
  };
}
