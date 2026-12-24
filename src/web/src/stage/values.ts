// The values a stage shows, each with its id in the maps (wire/values). What can't be read is not here, or has its short sign and no
// figure; an old reading is the last figure, marked stale. Nothing is worked out in place of a reading.
import { level as levelText, machText } from '../openLeg.ts';
import type { AltimeterSetting, Snapshot, Value } from '../state.ts';
import { hasPlan } from '../viewModel.ts';
import { altitudeText, formatNumber, formatTime } from '../wire/format.ts';
import { live } from '../wire/select.ts';

export interface StageValue {
  wire: string; label: string;
  /** Null exactly where a sign stands. */
  figure: string | null;
  unit?: string;
  tag?: { wire: string; text: string; muted: boolean };
  /** A line under it: what the plan has. */
  under?: { wire: string; text: string };
  /** Which way the wind blows, for its arrow, against the track flown: 0 is ahead and points up. Left out while the track is not known. */
  toDeg?: number;
  state: 'ok' | 'stale' | 'sign'; sign?: string;
  /** The one large value of the stage. */
  lead?: true;
}

/** Where on the line a flight's aircraft was last placed by a reading (`remember` in model.ts). */
export interface LastPlace { flight: string; at: number }
/** What the page knows beside the snapshot. `lost`: it has no connection to the core. */
export interface Page { lost: boolean; last?: LastPlace | null }

/** A reading that may be drawn: a number, now or an old one. Null for one that can't be read. */
function reading(v: Value | undefined, page: Page): { n: number; state: 'ok' | 'stale' } | null {
  if (!v || v.state === 'unavailable' || typeof v.value !== 'number' || !Number.isFinite(v.value)) return null;
  return { n: v.value, state: page.lost || v.state === 'stale' ? 'stale' : 'ok' };
}
/** The sim's pitch, only while it is a fresh one. */
export const freshPitch = (s: Snapshot, page: Page): number | null => {
  const r = reading(live.pitch(s), page);
  return r?.state === 'ok' ? r.n : null;
};
/** What is worked out from the aircraft's place is as old as the place. */
const placedNow = (s: Snapshot, page: Page) => (!page.lost && live.sim(s) === 'running' ? 'ok' as const : 'stale' as const);

export function toGo(s: Snapshot, page: Page): StageValue | null {
  const nm = live.toGo(s);
  return nm == null ? null : { wire: 'air.togo', label: 'To go', figure: formatNumber(nm), unit: 'nm', state: placedNow(s, page) };
}

const NOT_READ = 'not read';
/** "STD", "QNH 1013", "QFE 990". One that fits none of the three has its figure alone. */
export function altimeterTag(a: AltimeterSetting | undefined, fresh: boolean): { text: string; muted: boolean } {
  if (!a || !fresh) return { text: NOT_READ, muted: true };
  const hpa = String(Math.round(a.hpa));
  return { text: { std: 'STD', qnh: `QNH ${hpa}`, qfe: `QFE ${hpa}`, other: `${hpa} hPa` }[a.kind], muted: false };
}

/** The plan's level where the aircraft is, else its first cruise level, which is not said to be the one here. */
function planLevel(s: Snapshot): StageValue['under'] {
  const here = levelText(live.plannedLevel(s)), first = levelText(live.plan(s)?.initialAltitudeFt);
  const text = here ? `plan ${here} here` : first && `plan ${first}`;
  return text ? { wire: 'air.level.plan', text } : undefined;
}

export function level(s: Snapshot, page: Page): StageValue | null {
  const pressure = reading(live.pressureAltitude(s), page), altitude = reading(live.altitude(s), page);
  const text = altitudeText(pressure?.n ?? null, altitude?.n ?? null);
  if (!text) return null;
  const under = planLevel(s);
  const state = (text.text.startsWith('FL') ? pressure : altitude)!.state;
  return {
    wire: 'air.level', label: 'Level', figure: text.text, ...(text.unit && { unit: text.unit }), state,
    tag: { wire: 'air.alt', ...altimeterTag(live.altimeter(s), placedNow(s, page) === 'ok') },
    ...(under && { under }),
  };
}

/** The Mach number stands beside the airspeed from this level up, as on today's page. */
const MACH_FROM = 25000;
export function airspeed(s: Snapshot, page: Page): StageValue | null {
  const ias = reading(live.indicatedSpeed(s), page), pressure = reading(live.pressureAltitude(s), page), mach = reading(live.mach(s), page);
  if (!ias) return null;
  const text = pressure && Math.round(pressure.n / 100) * 100 >= MACH_FROM ? machText(mach?.n) : null;
  return { wire: 'air.ias', label: 'IAS', figure: formatNumber(ias.n), unit: text ? `kt, ${text}` : 'kt', state: text && mach?.state === 'stale' ? 'stale' : ias.state };
}

export function groundSpeed(s: Snapshot, page: Page): StageValue | null {
  const gs = reading(live.groundSpeed(s), page);
  return gs && { wire: 'air.gs', label: 'Ground speed', figure: formatNumber(gs.n), unit: 'kt', state: gs.state };
}

/** Its speed, and its arrow against the track, as the line is drawn: a wind from behind points ahead. Both the wind and the track are true. */
export function wind(s: Snapshot, page: Page): StageValue | null {
  const from = reading(live.windFrom(s), page), kt = reading(live.windSpeed(s), page);
  if (!from || !kt) return null;
  const track = live.figures(s)?.trackDeg ?? null;
  return { wire: 'air.wind', label: 'Wind', figure: formatNumber(kt.n), unit: 'kt', ...(track !== null && { toDeg: Math.round((((from.n + 180 - track) % 360) + 360) % 360) % 360 }), state: from.state === 'stale' ? 'stale' : kt.state };
}

/** The plan's fuel at the last point passed, and it says so. The sim's own figure is not proven to be the aircraft's (plan.ts), so it is not shown. */
export function fuel(s: Snapshot, page: Page): StageValue | null {
  const kg = live.plannedFuelHere(s);
  // A free flight has no plan that could tell it: its place closes.
  if (!live.plan(s) && !hasPlan(live.start(s)?.scenario)) return null;
  return kg == null ? { wire: 'air.fuel', label: 'Fuel', figure: null, state: 'sign', sign: 'no reading' }
    : { wire: 'air.fuel', label: 'Fuel, plan', figure: formatNumber(kg), unit: 'kg', state: placedNow(s, page) };
}

/** An estimate from where the aircraft is, and it says so. */
export function landing(s: Snapshot, page: Page): StageValue | null {
  const at = live.landingAbout(s);
  return at == null ? null : { wire: 'air.eta', label: 'Landing', figure: `about ${formatTime(at).slice(0, -1)}`, unit: 'Z', state: placedNow(s, page) };
}

/** Those that are there, in their order. The first of them is the large one: without a way to go that is the level. */
export const inOrder = (...all: (StageValue | null)[]): StageValue[] =>
  all.filter((v) => v !== null).map((v, i) => (i === 0 ? { ...v, lead: true } : v));
