// The foot of a stage: each airport with its times, its weather in a few words, its runway and its ATIS. What the top of the page tells of an
// airport is left out here (facts.ts). Every written time is real UTC; only the word for the light at the landing follows the sim's time.
import type { ScreenStage } from '../flightScreen.ts';
import type { AirportWeather, Snapshot, WeatherReport } from '../state.ts';
import { approachWords, differsWords } from '../weatherWords.ts';
import { degreesText, formatNumber, formatTime } from '../wire/format.ts';
import { live } from '../wire/select.ts';
import { localAt } from '../wire/zone.ts';
import { factAt, factsOfAll, type AirportFact, type Fact, type Kind } from './facts.ts';
import { listOf, shearOf, type AirportList } from './footList.ts';
import { endsOf } from '../flightPage.ts';
import { heightAt, isDark, notBefore, type Ends } from './light.ts';
import { drawnAt } from './fork.ts';
import { gateAt, landsAt, leavesAt, type LineModel } from './linePlace.ts';
import { anotherRunway, inUse, usedAt, type End } from './runway.ts';
import type { Spot } from './sun.ts';
import { fromProgram, thenOf } from './then.ts';
import type { StageValue } from './values.ts';
import { codesOf, covers, isClear, isOld, LOW, madeAt, mostly, pictureOf, wordOf, type Picture } from './weather.ts';

/** A cell of the brief. `text` null: the report does not say it, and the others keep their columns. `wind`: the arrow in the place of its sign. */
export interface Cell {
  key: AirportFact; wire: string; icon?: string; wind?: { toDeg: number; kt: number; gustKt: number | null }; label?: string; text: string | null; muted?: string;
  /** What the forecast has for the landing instead. */
  then?: string;
  mark?: string;
}
/** The clocks of an airport. Without its zone there is no local time. `kind`: what goes before them where they are an estimate. */
export interface Times { kind?: 'about'; local: { time: string; word: string } | null; zulu: string; note: string | null; said: string }
export interface AirportView {
  end: End; icao: string;
  word: string | null; icon: string | null; none: string | null;
  /** The time of an old report, and what is said before it where nobody sees its sign. */
  age: string | null; ageSaid?: string;
  /** The weather the forecast has for the landing, where it is another one. */
  forecast: string | null;
  cells: Cell[];
  /** The report as it was sent, or the ATIS that has none: text and nothing else. */
  sent: string | null;
  /** What it is, for the switch that shows it. */
  sentAs: 'METAR' | 'ATIS';
  /** Wind shear, which nobody should have to look for. */
  caution?: string;
  differs: string | null;
  picture: Picture;
  list: AirportList;
}
export interface FootAirport extends AirportView {
  times: Times;
  /** The one that shows where only one has room: the departure until take-off, then the arrival. */
  first: boolean;
  /** Before off blocks the departure's city stands behind it, and the arrival's comes back with the taxi in. */
  city: 'bright' | 'off';
  /** Where on the line its weather is drawn; null: behind the foot. */
  onLine: number | null;
}

/** Under this there is no arrow. */
const LEAST = 4;
type Told = Omit<Cell, 'key'>;
function windOf(r: WeatherReport, across: number | null | undefined): Told | null {
  const { windKt: kt, windFromDeg: deg, gustKt, windVariable } = r;
  if (kt === null) return null;
  const text = kt === 0 ? 'calm' : `${deg !== null ? `${degreesText(deg)} ` : windVariable ? 'variable ' : ''}${kt} kt${gustKt === null ? '' : `, gusts ${gustKt}`}${across ? `, crosswind ${across}` : ''}`;
  return { wire: 'foot.wind', label: 'Wind', text, ...(deg !== null && !windVariable && kt >= LEAST ? { wind: { toDeg: (deg + 180) % 360, kt, gustKt } } : { icon: 'wind' }) };
}
function sightOf(r: WeatherReport): Told {
  const m = r.visibilityM, far = m === null ? null : r.visibilityOrMore && m >= 10000 ? 'over 10 km' : m >= LOW ? `${Math.floor(m / 1000)} km` : `${formatNumber(m)} m`;
  return { wire: 'foot.vis', icon: 'eye', label: 'Visibility', text: far && `${far}${r.visibilitySide ? ` ${r.visibilitySide}` : ''}` };
}
/** The lowest base of a cloud that hides most of the sky; less than that has its word too. */
function cloudOf(w: AirportWeather, r: WeatherReport): Told {
  const cell = { wire: 'foot.cloud', icon: 'cloud', label: 'Cloud' }, one = mostly(r);
  if (!one) return { ...cell, text: isClear(w) ? 'clear' : r.noClouds ? 'none significant' : null };
  const cover = covers.get(one.cover)!, word = cover === 'hidden' ? 'sky obscured' : cover, storm = r.clouds.some((c) => c.kind === 'CB') && !codesOf(r).some((c) => c.how === 'TS');
  const base = one.baseFt === null ? null : `${formatNumber(one.baseFt)} ft`;
  return { ...cell, text: base === null ? word : cover === 'broken' || cover === 'overcast' ? base : `${word}, ${base}`, ...(storm && { muted: 'CB' }) };
}

/** A row of cells. One that is left out closes the row up, and so nothing is kept for one that is only missing. */
function rowOf(cells: (Cell | null)[]): Cell[] {
  const there = cells.filter((c) => c !== null);
  return there.length === cells.length && there.some((c) => c.text !== null) ? there : there.filter((c) => c.text !== null);
}

export interface AirportOptions {
  /** The page has no connection, so nothing is known of the weather of now. */
  lost?: boolean;
  /** What the top of the page tells already. */
  top?: ReadonlySet<Fact>;
  /** The report is shown as it was sent: it says all of it itself. */
  raw?: boolean;
  /** The flight has landed: the runway and the forecast for the landing are over. */
  landed?: boolean;
}
/** One airport of the foot. Null where the flight has none at that end. `name`: as the page knows it. `dark`: the sun is down there when it is flown from or to. */
export function airportAt(s: Snapshot, end: End, icao: string | null, name: string | null, dark: boolean, { lost = false, top = new Set(), raw = false, landed = false }: AirportOptions = {}): AirportView | null {
  const told = (end === 'from' ? live.weatherFrom(s) : live.weatherTo(s)) ?? null;
  if (!told && !icao) return null;
  const now = live.now(s), w: AirportWeather = told ?? { icao: icao!, source: null, letter: null, was: null, at: null, readAt: null, report: null, text: null, why: null, differs: null };
  const r = w.report, old = !!r && (lost || isOld(w, now)), { runway, from } = inUse(s, end), approach = r && approachWords(r)?.replace(/ approach$/, '');
  const forecast = end === 'to' && r && !old && !landed ? thenOf(w, r) : null;
  const cell = (kind: Kind, of: Told | null): Cell | null => { const key = factAt(end, kind); return of && !top.has(key) ? { key, ...of } : null; };
  const wind = r && cell('wind', windOf(r, top.has(factAt(end, 'across')) ? null : w.acrossKt)), level = end === 'to' && r?.transitionLevel != null ? `, TL ${r.transitionLevel}` : '';
  const shear = shearOf(w), made = old ? madeAt(w) : null;
  const cells = raw && w.text ? [] : [
    ...(wind ? [wind] : []),
    ...rowOf([cell('visibility', r && sightOf(r)), cell('cloud', r && { ...cloudOf(w, r), ...(forecast?.cloud && { then: `then ${forecast.cloud}` }) })]),
    ...rowOf([
      cell('runway', end === 'to' && landed ? null : { wire: 'foot.rwy', icon: 'runway', label: 'Runway', text: anotherRunway(s, end) ? null : runway && [runway, approach].filter(Boolean).join(', '), ...(from === 'plan' ? { muted: 'plan' } : from === 'used' && usedAt(s, end)!.plan && { muted: `plan ${usedAt(s, end)!.plan}` }) }),
      cell('qnh', r && { wire: 'foot.qnh', icon: 'gauge', text: r.qnhHpa === null ? null : `QNH ${r.qnhHpa}${level}` }),
      // Only the network has an ATIS, and the letter is that of the report that stands here now.
      cell('atis', w.source === 'atis' && w.letter && !old && live.online(s) ? { wire: 'foot.atis', icon: 'radio', text: `ATIS ${w.letter}`, ...(w.was && { mark: 'new' }) } : null),
    ]),
  ];
  return {
    end, icao: w.icao, ...wordOf(w, dark), age: made ? formatTime(made) : old ? 'old reading' : null, ...(made && { ageSaid: made === w.at ? 'Old report of' : 'Old reading of' }), none: r ? null : 'No weather report',
    forecast: forecast?.weather ? `then ${forecast.weather}` : null, cells, sent: w.text, sentAs: fromProgram(w) ? 'METAR' : 'ATIS', ...(shear && { caution: shear }), differs: old ? null : differsWords(w), picture: lost ? {} : pictureOf(w, now), list: listOf(s, end, w, name, lost, old, forecast?.listed),
  };
}

const ms = (at: string | null | undefined) => { const t = at ? Date.parse(at) : NaN; return Number.isNaN(t) ? null : t; };
/** So near to the sunrise or the sunset the sun is just up, or going down. */
const NEAR = 3600000;
/** The light at a place at a moment of the real clock, by the sim's time where that is read. Null where nobody knows the place. */
export function lightWord(s: Snapshot, spot: Spot | null, at: number): string | null {
  const dark = (moment: number) => { const h = heightAt(s, spot, moment); return h === null ? null : isDark(h); }, then = dark(at);
  return then === null ? null : then ? 'dark' : dark(at - NEAR) ? 'sun just up' : dark(at + NEAR) ? 'sun going down' : 'day';
}
/** `landing`: the clock is the one of the landing, else that of now. Without the connection nobody says "now". */
function timesOf(s: Snapshot, zone: number | undefined, spot: Spot | null, landing: number | null, lost: boolean, kind?: Times['kind']): Times {
  const at = landing ?? ms(live.now(s)), time = localAt(at, zone), zulu = landing === null ? formatTime(live.now(s)) : formatTime(new Date(landing).toISOString());
  const light = landing === null ? null : lightWord(s, spot, landing), of = kind ? `${kind} ` : '', note = landing === null ? (lost ? null : 'now') : light ? `landing, ${light}` : 'landing';
  return { ...(kind && { kind }), local: time === null ? null : { time, word: 'local' }, zulu, note, said: [time && `Local ${of + time}`, `${of + zulu.slice(0, -1)} UTC`, note].filter(Boolean).join(', ') };
}

export interface FootOptions { lost?: boolean; /** The values at the top of the page. */ top?: readonly StageValue[]; /** How the pilot has each airport told. */ modes?: { from?: 'brief' | 'metar'; to?: 'brief' | 'metar' } }
/** The airports of the foot. Both are given; where one alone has room it is the one that is `first`. */
export function footOf(s: Snapshot, stage: ScreenStage, line: LineModel, ends: Ends, names: { from: string | null; to: string | null }, { lost = false, top = [], modes = {} }: FootOptions = {}): FootAirport[] {
  const { from, to } = endsOf(s), onGround = stage === 'prepare' || stage === 'taxiOut', landed = stage === 'taxiIn', now = ms(live.now(s)), facts = factsOfAll(top);
  // In question with the booking: it is away from the top then, and does not come down here.
  if (live.standing(s)?.asks) facts.add('dep.runway');
  // One that is over is no landing to come.
  const lands = landsAt(s), expected = ms(lands?.at), landing = landed || expected === null || (now !== null && expected < now) ? null : expected;
  // Going back both ends are one airport: it is told once, with the landing.
  const left = live.goingTo(s)?.kind === 'back' ? null : airportAt(s, 'from', from, names.from, isDark(heightAt(s, ends.from, (stage === 'prepare' ? ms(leavesAt(s)) : null) ?? now)), { lost, top: facts, raw: modes.from === 'metar' });
  const right = airportAt(s, 'to', to, names.to, isDark(heightAt(s, ends.to, landed ? now : notBefore(now, expected ?? ms(live.planLanding(s))))), { lost, top: facts, raw: modes.to === 'metar', landed });
  const one = (view: AirportView | null, first: boolean, gate: number, parked: boolean, times: Times): FootAirport[] => (view ? [{
    ...view, times, first, city: parked ? 'bright' : 'off', onLine: parked ? null : drawnAt(line.fork)(gate), picture: stage !== 'unknown' && (parked || (gate >= line.camera.from && gate <= line.camera.to)) ? view.picture : {},
  }] : []);
  return [
    ...one(left, onGround || !right, gateAt.to, stage === 'prepare', timesOf(s, live.zoneFrom(s), ends.from, null, lost)),
    ...one(right, !onGround || !left, gateAt.ld, stage === 'prepare' || landed, timesOf(s, live.zoneTo(s), ends.to, landing, lost, landing !== null && lands!.kind === 'estimate' ? 'about' : undefined)),
  ];
}
