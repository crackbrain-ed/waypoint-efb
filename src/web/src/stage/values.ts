// The values a stage shows, each with its id in the maps (wire/values). What can't be read is not here, or has its short sign and no
// figure; an old reading is the last figure, marked stale, with the time it was read. Nothing is worked out in place of a reading.
import { level as levelText, machText, runwayDeg } from '../openLeg.ts';
import type { Snapshot, Value } from '../state.ts';
import { hasPlan } from '../viewModel.ts';
import { altitudeText, formatNumber, formatTime, verticalSpeedText } from '../wire/format.ts';
import { live } from '../wire/select.ts';
import type { Activities } from './activity.ts';
import { altimeterTag } from './altimeter.ts';
import type { LineModel } from './linePlace.ts';
import { ownList, planFigure, underRows, type StageList } from './more.ts';
import { inUse, planTag, runwayRows, type End } from './runway.ts';
import { allOldSince, rateNow } from './sentence.ts';

/** How good a figure is. An old one can't be made without the time it was read; null: nobody can say when. */
export type Good = { state: 'ok' } | { state: 'stale'; at: string | null; /** The sentence of the stage says it for all of them. */ said?: true };
interface Drawn {
  wire: string; label: string;
  /** Before the label: the sign of what is loaded. */
  icon?: string;
  tag?: { wire: string; text: string; muted: boolean; tone?: 'caution'; /** Before its word: the sign of the caution. */ icon?: string; said?: string };
  /** A code and no number: it changes at once. */
  code?: true;
  /** A name in place of a figure, a size smaller than the large one. */
  word?: true;
  /** A line under it: what the plan has. */
  under?: { wire: string; text: string };
  /** Which way the wind blows, for its arrow, against the track flown: 0 is ahead and points up. Left out while the track is not known. */
  toDeg?: number;
  /** What it was, for a moment after it changed. */
  was?: string;
  /** The one large value of the stage. */
  lead?: true;
  /** What is one press away: the facts behind it. The large value has the list of the whole stage. */
  more: StageList;
}
/** A figure, or a short sign in its place. */
export type StageValue = Drawn & (({ figure: string; unit?: string; sign?: undefined } & Good) | { figure: null; unit?: undefined; state: 'sign'; sign: string });

/** Where on the line a flight's aircraft was last placed by a reading (`remember` in model.ts). `near`: the approach on which it has come near the landing. `forks`: how often the flight had left its line; `drawn`: where it was drawn then. `view`: the part of the line in the picture, and since when. */
export interface LastPlace { flight: string; at: number; near?: number; forks?: number; drawn?: number; view?: Pick<LineModel['camera'], 'from' | 'to' | 'part'> & { since: string } }
/** What the page knows beside the snapshot. `lost`: it has no connection to the core. */
export interface Page {
  lost: boolean; last?: LastPlace | null;
  /** The ask the pilot brought forward, by its id. */
  front?: string | null;
  /** The flight for which the pilot put the page's own ask for the sim away. */
  later?: string | null;
  /** In an emergency: the flight whose whole page the pilot asked for, and the airport they went on to. */
  everything?: string | null; near?: string | null;
  /** The map of the activities. Without it a step has its name and no small steps. */
  acts?: Activities;
}

/** A reading that may be drawn: a number, now or an old one. Null for one that can't be read. */
export function reading(v: Value | undefined, page: Page): { n: number; good: Good; at: string | null } | null {
  if (!v || v.state === 'unavailable' || typeof v.value !== 'number' || !Number.isFinite(v.value)) return null;
  return { n: v.value, at: v.at, good: page.lost || v.state === 'stale' ? { state: 'stale', at: v.at } : { state: 'ok' } };
}
/** What is made of several readings is as old as the first old one of them. */
export const oldest = (...all: Good[]): Good => all.find((g) => g.state === 'stale') ?? { state: 'ok' };
/** The sim's pitch, only while it is a fresh one. */
export const freshPitch = (s: Snapshot, page: Page): number | null => {
  const r = reading(live.pitch(s), page);
  return r?.good.state === 'ok' ? r.n : null;
};
/** What is worked out from the aircraft's place is as old as the place. */
export const placedNow = (s: Snapshot, page: Page): Good => (!page.lost && live.sim(s) === 'running' ? { state: 'ok' } : { state: 'stale', at: live.simReadAt(s) });

/** So near to the plan's level, in feet, it is on it. */
export const ON_PLAN = 200;
/** What is made of the levels of now and of the plan: only where both are there. In hundreds of feet, above 0 where the aircraft is higher. */
export function offPlan(s: Snapshot, page: Page): number | null {
  const pressure = reading(live.pressureAltitude(s), page), altitude = reading(live.altitude(s), page), here = live.plannedLevel(s);
  const now = pressure && pressure.n >= 18000 ? pressure : altitude ?? pressure;
  return now && here != null ? Math.round((now.n - here) / 100) * 100 : null;
}

export function toGo(s: Snapshot, page: Page): StageValue | null {
  const nm = live.toGo(s);
  return nm == null ? null : { wire: 'air.togo', label: 'To go', figure: formatNumber(nm), unit: 'NM', ...placedNow(s, page), more: ownList.toGo(s, page) };
}

/** The plan's level where the aircraft is, else its first cruise level, which is not said to be the one here. On the way down that one is behind. */
function planLevel(s: Snapshot, down: boolean): StageValue['under'] {
  const here = levelText(live.plannedLevel(s)), first = down ? null : levelText(live.plan(s)?.initialAltitudeFt);
  const text = here ? `plan ${here} here` : first && `plan ${first}`;
  return text ? { wire: 'air.level.plan', text } : undefined;
}

export function level(s: Snapshot, page: Page, down = false): StageValue | null {
  const pressure = reading(live.pressureAltitude(s), page), altitude = reading(live.altitude(s), page);
  const text = altitudeText(pressure?.n ?? null, altitude?.n ?? null);
  if (!text) return null;
  const under = planLevel(s, down), high = text.text.startsWith('FL'), read = (high ? pressure : altitude)!;
  return {
    wire: 'air.level', label: 'Level', figure: text.text, ...(text.unit && { unit: text.unit }), ...read.good,
    tag: altimeterTag(s, page),
    ...(under && { under }), more: ownList.level(s, page, read, down),
  };
}

/** The Mach number stands beside the airspeed from this level up. */
const MACH_FROM = 25000;
export function airspeed(s: Snapshot, page: Page): StageValue | null {
  const ias = reading(live.indicatedSpeed(s), page), pressure = reading(live.pressureAltitude(s), page), mach = reading(live.mach(s), page);
  if (!ias) return null;
  const text = pressure && Math.round(pressure.n / 100) * 100 >= MACH_FROM ? machText(mach?.n) : null;
  return {
    wire: 'air.ias', label: 'IAS', figure: formatNumber(ias.n), unit: text ? `kt, ${text}` : 'kt', ...(text ? oldest(ias.good, mach!.good) : ias.good),
    more: ownList.airspeed(s, page, ias, ...(text ? [mach!] : [])),
  };
}

/** "x4". */
export const rateText = (rate: number): string => `x${Math.round(rate * 100) / 100}`;
export function groundSpeed(s: Snapshot, page: Page, wire: 'air.gs' | 'txo.gs' = 'air.gs'): StageValue | null {
  const gs = reading(live.groundSpeed(s), page), rate = page.lost ? null : rateNow(s);
  return gs && { wire, label: 'Ground speed', ...(rate !== null && { tag: { wire, text: rateText(rate), muted: false, said: 'sim rate' } }), figure: formatNumber(gs.n), unit: 'kt', ...gs.good, more: ownList.groundSpeed(s, page, gs) };
}

/** Where a wind blows to, against a direction: 0 is along it. */
export const blowsTo = (from: number, along: number): number => Math.round((((from + 180 - along) % 360) + 360) % 360) % 360;

/** Its speed, and its arrow against the track, as the line is drawn: a wind from behind points ahead. Both the wind and the track are true. */
export function wind(s: Snapshot, page: Page): StageValue | null {
  const from = reading(live.windFrom(s), page), kt = reading(live.windSpeed(s), page);
  if (!from || !kt) return null;
  const track = live.track(s) ?? null;
  return {
    wire: 'air.wind', label: 'Wind', figure: formatNumber(kt.n), unit: 'kt', ...(track !== null && { toDeg: blowsTo(from.n, track) }), ...oldest(from.good, kt.good),
    more: ownList.wind(s, page, from, kt, track),
  };
}

/** On the ground against the runway, whose number is all that is known of a direction there. */
export function windOnGround(s: Snapshot, page: Page, end: End): StageValue | null {
  const from = reading(live.windFrom(s), page), kt = reading(live.windSpeed(s), page), heading = runwayDeg(inUse(s, end).runway);
  if (!from || !kt) return null;
  return { wire: 'txo.wind', label: 'Wind', figure: formatNumber(kt.n), unit: 'kt', ...(heading !== null && { toDeg: blowsTo(from.n, heading) }), ...oldest(from.good, kt.good), more: ownList.wind(s, page, from, kt, null, 'txo.wind') };
}

/** Climbing or descending, in hundreds. In level flight the word stands under the name the stage has for it. */
export function verticalSpeed(s: Snapshot, page: Page, name: 'Climb rate' | 'Descent rate', three: boolean = false): StageValue | null {
  const vs = reading(live.verticalSpeed(s), page);
  if (!vs) return null;
  const { word, text, unit } = verticalSpeedText(vs.n), more = ownList.verticalSpeed(s, page, vs, three);
  return word === 'Level' ? { wire: 'air.vs', label: name, figure: word, ...vs.good, more } : { wire: 'air.vs', label: word, figure: text, unit, ...vs.good, more };
}

/** The runway the aircraft flies to, in so many miles. Without a runway it is the way to go. */
export function runwayAhead(s: Snapshot, page: Page): StageValue | null {
  const nm = live.toGo(s), { runway, from } = inUse(s, 'to'), way = toGo(s, page), tag = planTag(from, 'air.run');
  if (nm == null || !way || runway === null) return way;
  return { ...way, wire: 'air.run', label: `Runway ${runway} in`, ...(tag && { tag }), more: { title: 'Runway', rows: [...runwayRows(s, page, 'to'), ...way.more.rows] } };
}

/** The plan's fuel at the last point passed, and it says so. The sim's own figure is not proven to be the aircraft's (plan.ts), so it is not shown. */
export function fuel(s: Snapshot, page: Page): StageValue | null {
  const kg = live.plannedFuelHere(s);
  // A free flight has no plan that could tell it: its place closes.
  // Elsewhere than booked the plan says nothing of the fuel.
  if ((!live.plan(s) && !hasPlan(live.start(s)?.scenario)) || live.goingTo(s)) return null;
  const more = ownList.fuel(s, kg == null);
  return kg == null ? { wire: 'air.fuel', label: 'Fuel', figure: null, state: 'sign', sign: 'no reading', more }
    : { wire: 'air.fuel', label: 'Fuel, plan', ...planFigure(s, kg), ...placedNow(s, page), more };
}

/** An estimate from where the aircraft is, and it says so. */
export function landing(s: Snapshot, page: Page): StageValue | null {
  const at = live.landingAbout(s);
  return at == null ? live.notHeadingThere(s) ? { wire: 'air.eta', label: 'Landing', figure: null, state: 'sign', sign: 'not known', more: ownList.landing(s, page) } : null : { wire: 'air.eta', label: 'Landing', figure: `about ${formatTime(at).slice(0, -1)}`, unit: 'Z', ...placedNow(s, page), more: ownList.landing(s, page) };
}

/** A value read so shortly before the others is as old as they are, in milliseconds. */
const TOGETHER = 60000;
/** Whether the one time that the sentence gives for all values is that of this one too. */
export const timeSaid = (at: string | null, since: string | null | undefined): boolean => at !== null && !!since && Math.abs(Date.parse(since) - Date.parse(at)) < TOGETHER;
/** One that is old with all the others leaves its age to the sentence. One that was old before them keeps its own. */
function ageOnce(v: StageValue, since: string | null | undefined): StageValue {
  return v.state === 'stale' && timeSaid(v.at, since) ? { ...v, said: true } : v;
}

/** The same for a value beside the others. */
export const ageOf = (s: Snapshot, page: Page, v: StageValue): StageValue => ageOnce(v, allOldSince(s, page));

/**
 * Those that are there, in their order. Without the core nothing is of now, also what no sim gives, such as the runway. The first of them is the large one: without a way to go that is the level. It carries the list of the
 * stage, with its own facts at the end.
 */
export const inOrder = (s: Snapshot, page: Page, list: StageList, ...all: (StageValue | null)[]): StageValue[] =>
  all.filter((v) => v !== null).map((v) => ageOnce(page.lost && v.state === 'ok' ? { ...v, state: 'stale', at: live.simReadAt(s) } : v, allOldSince(s, page))).map((v, i) => (i === 0 ? { ...v, lead: true, more: { title: list.title, rows: [...list.rows, ...v.more.rows], ...underRows(list) } } : v));
