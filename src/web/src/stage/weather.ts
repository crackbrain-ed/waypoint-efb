// The weather of an airport as its report has it: the picture, the few words of the foot, and the list behind the name. Nothing is worked out
// that no report said, and what the picture shows stands in the words as well.
import { briefBox } from '../brief.ts';
import type { AirportWeather, BriefLine, Snapshot, WeatherReport } from '../state.ts';
import { approachWords, codeWords, differsWords } from '../weatherWords.ts';
import { degreesText, formatAge, formatNumber, formatTime } from '../wire/format.ts';
import { nameOf } from '../wire/names.ts';
import { live } from '../wire/select.ts';
import { oldText } from './old.ts';
import { inUse, type End } from './runway.ts';

/** So long after it was made a report stands for the weather of now, in minutes. After it no picture is drawn, and its words have their age. */
export const pictureFresh = 90;
/** Under this many metres one sees badly, and under the second hardly. */
export const LOW = 5000, HIDDEN = 1000;

type Cover = 'few' | 'scattered' | 'broken' | 'overcast' | 'hidden';
export interface Picture {
  clouds?: { cover: Exclude<Cover, 'hidden'> | 'VV'; baseFt: number | null }[];
  precip?: { kind: 'rain' | 'snow'; strength: 'light' | 'plain' | 'heavy' };
  fog?: 'mist' | 'fog';
  storm?: true;
}
const covers = new Map(Object.entries<Cover>({ FEW: 'few', SCT: 'scattered', BKN: 'broken', OVC: 'overcast', VV: 'hidden' }));
const coverWords: Record<Cover, string> = { few: 'few clouds', scattered: 'scattered clouds', broken: 'broken cloud', overcast: 'overcast', hidden: 'sky hidden' };
const rank = [...covers.values()];

/** When the report was made, else when it was read; null where neither can be told. */
const madeAt = (w: AirportWeather): string | null => [w.at, w.readAt].find((t) => t !== null && !Number.isNaN(Date.parse(t))) ?? null;
export function isOld(w: AirportWeather, now: string): boolean {
  const at = madeAt(w);
  return at === null || Date.parse(now) - Date.parse(at) > pictureFresh * 60000;
}

/** The weather codes at the airport itself: what is nearby is in the words alone, and so is what nobody knows. */
const codesOf = (r: WeatherReport) => r.weather.flatMap((code) => {
  const [, sign, how, what] = /^([+-]?)(MI|PR|BC|DR|BL|SH|TS|FZ)?((?:[A-Z]{2})*)$/.exec(code) ?? [];
  return what === undefined ? [] : [{ sign, how: how ?? '', what: (what.match(/../g) ?? []) as string[] }];
});

/** No cloud is there: the report says so, or it was read whole and has none. The sim tells of none at all, so there it says nothing. */
export const isClear = (w: AirportWeather): boolean => {
  const r = w.report;
  return !!r && !r.clouds.length && !r.unread.length && !r.weather.length && (r.noClouds || w.source !== 'sim' && !r.notGiven.length && !r.missing.length && r.visibilityM !== null) && seen(r) >= LOW;
};
/** How far one sees at the least; without a figure nobody says that it is little. */
const seen = (r: WeatherReport) => Math.min(...[r.visibilityM, r.lowestM].map((m) => m ?? Infinity));

/** On the ground or in patches: nothing falls, and the fog is not whole. */
const SHALLOW = /^(DR|BL|MI|BC|PR)$/;
/** What falls, and what one sees badly through. */
const RAIN = /^(RA|DZ)$/, SNOW = /^(SN|SG)$/, FOG = /^FG$/, MIST = /^(FG|BR|HZ)$/;

/** What is drawn. Without a report, with an old one and with a code nobody knows: nothing of it. */
export function pictureOf(w: AirportWeather | null | undefined, now: string): Picture {
  const r = w?.report;
  if (!w || !r || isOld(w, now)) return {};
  const codes = codesOf(r), has = (what: RegExp) => codes.find((c) => !SHALLOW.test(c.how) && c.what.some((x) => what.test(x)));
  const clouds = r.clouds.flatMap(({ cover, baseFt }) => { const known = covers.get(cover); return known ? [{ cover: known === 'hidden' ? cover as 'VV' : known, baseFt }] : []; });
  const rain = has(RAIN), falls = rain ?? has(SNOW), sees = seen(r);
  const patches = codes.some((c) => c.what.some((x) => MIST.test(x)));
  const fog = has(FOG) || sees < HIDDEN ? 'fog' : patches || sees < LOW ? 'mist' : null, storm = codes.some((c) => c.how === 'TS') || r.clouds.some((c) => c.kind === 'CB');
  return {
    ...(clouds.length && { clouds }), ...(fog && { fog }), ...(storm && { storm }),
    ...(falls && { precip: { kind: rain ? 'rain' : 'snow', strength: falls.sign === '-' ? 'light' : falls.sign === '+' ? 'heavy' : 'plain' } }),
  };
}

/** The weather in a word or two, with its sign. `dark`: the sun is down there. */
export function wordOf(w: AirportWeather, dark: boolean): { word: string | null; icon: string | null } {
  const r = w.report;
  if (!r) return { word: null, icon: null };
  const said = r.weather.map((code) => (codeWords(code) ?? code).replace(/^a /, '')), codes = codesOf(r), any = (what: RegExp) => codes.some((c) => c.what.some((x) => what.test(x)));
  const icon = codes.some((c) => c.how === 'TS') ? 'weather-storm' : any(SNOW) ? 'weather-snow' : any(RAIN) ? 'weather-rain' : any(MIST) ? 'weather-fog' : null;
  if (said.length) return { word: said.slice(0, 2).join(', '), icon: icon ?? 'cloud' };
  if (seen(r) < LOW) return { word: 'low visibility', icon: 'weather-fog' };
  const most = Math.max(-1, ...r.clouds.map((c) => rank.indexOf(covers.get(c.cover)!)));
  if (r.clouds.some((c) => c.kind === 'CB')) return { word: 'storm cloud', icon: 'weather-storm' };
  if (most >= 0) return { word: coverWords[rank[most]], icon: 'cloud' };
  return isClear(w) ? { word: 'clear', icon: dark ? 'moon' : 'weather-sun' } : { word: null, icon: null };
}

/** A cell of the brief: its last word says what it is, as the block has it. `wind`: the arrow in the place of its sign. */
export interface Cell { key: string; icon?: string; wind?: { toDeg: number; kt: number; gustKt: number | null }; label?: string; text: string; muted?: string }
/** Under this there is no arrow. */
const LEAST = 4;

function windCell(key: string, r: WeatherReport): Cell[] {
  const { windKt: kt, windFromDeg: deg, gustKt, windVariable } = r;
  if (kt === null) return [];
  const text = kt === 0 ? 'no wind' : `${deg !== null ? `${degreesText(deg)} ` : windVariable ? 'variable ' : ''}${kt} kt${gustKt === null ? '' : `, gusts ${gustKt}`}`;
  return [{ key, label: 'Wind', text, ...(deg !== null && !windVariable && kt >= LEAST ? { wind: { toDeg: (deg + 180) % 360, kt, gustKt } } : { icon: 'wind' }) }];
}
function sightCell(key: string, r: WeatherReport): Cell[] {
  const m = r.visibilityM;
  if (m === null) return [];
  const far = m >= LOW ? `${Math.floor(m / 1000)} km` : `${formatNumber(m)} m`;
  return [{ key, icon: 'eye', label: 'Visibility', text: `${r.visibilityOrMore && m >= 10000 ? 'over 10 km' : far}${r.visibilitySide ? ` ${r.visibilitySide}` : ''}` }];
}
/** The lowest layer that hides most of the sky, else the lowest one there is. */
function cloudCell(key: string, w: AirportWeather, r: WeatherReport): Cell[] {
  const known = r.clouds.filter((c) => covers.has(c.cover)).sort((a, b) => (a.baseFt ?? 0) - (b.baseFt ?? 0)), one = known.find((c) => rank.indexOf(covers.get(c.cover)!) > 1) ?? known[0];
  if (!one) return isClear(w) || r.noClouds ? [{ key, icon: 'cloud', label: 'Cloud', text: r.noClouds && !isClear(w) ? 'none that matters' : 'clear' }] : [];
  const cover = covers.get(one.cover)!, word = cover === 'hidden' ? 'sky hidden' : cover, storm = r.clouds.some((c) => c.kind === 'CB') && !codesOf(r).some((c) => c.how === 'TS');
  return [{ key, icon: 'cloud', label: 'Cloud', text: one.baseFt === null ? word : `${word}, ${formatNumber(one.baseFt)} ft`, ...(storm && { muted: 'storm cloud' }) }];
}

export interface AirportList { title: string; rows: { wire?: string; label: string; text?: string }[] }
export interface AirportView {
  end: End; icao: string;
  word: string | null; icon: string | null; age: string | null; none: string | null;
  cells: Cell[];
  /** The report as it was sent: text and nothing else. */
  sent: string | null;
  /** What it is, for the switch that shows it. */
  sentAs: 'METAR' | 'ATIS';
  differs: string | null;
  picture: Picture;
  list: AirportList;
}

const parts: Record<string, string> = {
  departure: 'Departure', cruise: 'Cruise', warnings: 'On the route', arrival: 'Arrival', runway: 'Runway', crosswind: 'Runway', fuel: 'Fuel', alternate: 'Alternate', landing: 'Landing', stable: 'Approach', times: 'Times',
};
/** A line of the core, whole. The name of its part stands before it once. */
function briefLine(line: BriefLine): { wire: string; label: string; text: string } {
  const label = parts[line.id] ?? 'Brief', text = `${line.before ?? ''}${line.strong ?? ''}${line.text}`.trim();
  return { wire: 'wx.brief', label, text: text.startsWith(`${label}: `) ? text.slice(label.length + 2).replace(/^./, (c) => c.toUpperCase()) : text };
}
/** The brief of today, as text or as figures, as the pilot has it in More. It stands with the airport it is about. */
function briefRows(s: Snapshot, end: End): AirportList['rows'] {
  const box = briefBox(s, []);
  if (!box || (box.title === 'Flight brief' ? 'from' : 'to') !== end) return [];
  const rows = box.lines ? box.lines.map(briefLine) : box.rows.map((r) => ({ wire: 'wx.brief', label: r.label, text: String(r.value ?? '') }));
  return rows.length ? [...rows, ...(box.foot ? [{ wire: 'wx.brief', label: 'Brief read from', text: box.foot }] : [])] : [];
}

const sourceOf = (w: AirportWeather): string | null => (w.source === 'atis' ? `ATIS${w.letter ? ` ${w.letter}` : ''}` : w.source === 'sim' ? 'the sim, at your aircraft' : w.source ? nameOf(w.source) : null);
function listOf(s: Snapshot, end: End, w: AirportWeather, name: string | null, lost: boolean): AirportList {
  const now = live.now(s), source = sourceOf(w), at = madeAt(w);
  return {
    title: name ? `${w.icao}, ${name}` : w.icao,
    rows: [
      ...(w.report ? [] : [{ wire: 'more.why', label: 'No weather report', text: w.why ?? '' }]),
      ...(source ? [{ wire: 'wx.source', label: 'Weather read from', text: source }] : []),
      ...(source && at ? [{ wire: 'wx.source', label: w.at ? 'Report of' : 'Read', text: lost ? formatTime(at) : `${formatTime(at)}, ${formatAge(at, now)}` }] : []),
      ...briefRows(s, end),
    ],
  };
}

/** One airport of the foot. Null where the flight has none at that end. `name`: as the page knows it. `dark`: the sun is down there when it is flown from or to. `lost`: the page has no connection, so nothing is known of the weather of now. */
export function airportAt(s: Snapshot, end: End, icao: string | null, name: string | null, dark: boolean, lost = false): AirportView | null {
  const told = (end === 'from' ? live.weatherFrom(s) : live.weatherTo(s)) ?? null;
  if (!told && !icao) return null;
  const now = live.now(s), w: AirportWeather = told ?? { icao: icao!, source: null, letter: null, was: null, at: null, readAt: null, report: null, text: null, why: null, differs: null };
  const r = w.report, old = !!r && (lost || isOld(w, now)), key = (what: string) => `${end === 'from' ? 'dep' : 'arr'}.${what}`, { runway, from } = inUse(s, end), approach = r && approachWords(r)?.replace(/ approach$/, '');
  return {
    end, icao: w.icao, ...(old ? { word: null, icon: null } : wordOf(w, dark)), age: old ? (lost && w.at && madeAt(w) === w.at ? `report of ${formatTime(w.at)}` : oldText(madeAt(w), now, lost)) : null, none: r ? null : 'No report',
    cells: [
      ...(r ? [...windCell(key('wind'), r), ...sightCell(key('visibility'), r), ...cloudCell(key('cloud'), w, r)] : []),
      ...(runway ? [{ key: key('runway'), icon: 'runway', label: 'Runway', text: [runway, approach].filter(Boolean).join(', '), ...(from === 'plan' && { muted: 'plan' }) }] : []),
      ...(r && r.qnhHpa !== null ? [{ key: key('qnh'), icon: 'gauge', text: `QNH ${r.qnhHpa}` }] : []),
    ],
    sent: w.text, sentAs: w.source === 'atis' ? 'ATIS' : 'METAR', differs: lost ? null : differsWords(w), picture: lost ? {} : pictureOf(w, now), list: listOf(s, end, w, name, lost),
  };
}
