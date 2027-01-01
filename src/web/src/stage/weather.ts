// The weather of an airport as its report has it: the picture, and the word or two beside the name. Nothing is worked out that no report said,
// and what the picture shows stands in the words as well. What the foot says of it is in foot.ts, the list behind the name in footList.ts.
import type { AirportWeather, WeatherReport } from '../state.ts';
import { codeWords } from '../weatherWords.ts';

/** So long after it was made a report stands for the weather of now, in minutes. After it no picture is drawn, and its words have their age. */
export const pictureFresh = 90;
/** Under this many metres one sees badly, and under the second hardly. */
export const LOW = 5000, HIDDEN = 1000;

export type Cover = 'few' | 'scattered' | 'broken' | 'overcast' | 'hidden';
export interface Picture {
  clouds?: { cover: Exclude<Cover, 'hidden'> | 'VV'; baseFt: number | null }[];
  precip?: { kind: 'rain' | 'snow'; strength: 'light' | 'plain' | 'heavy' };
  fog?: 'mist' | 'fog';
  storm?: true;
}
export const covers = new Map(Object.entries<Cover>({ FEW: 'few', SCT: 'scattered', BKN: 'broken', OVC: 'overcast', VV: 'hidden' }));
const coverWords: Record<Cover, string> = { few: 'few clouds', scattered: 'scattered clouds', broken: 'broken cloud', overcast: 'overcast', hidden: 'sky obscured' };
const rank = [...covers.values()];

/** The cloud that counts: the lowest layer that hides most of the sky, else the lowest one there is. */
export function mostly(r: WeatherReport): WeatherReport['clouds'][number] | null {
  const known = r.clouds.filter((c) => covers.has(c.cover)).sort((a, b) => (a.baseFt ?? 0) - (b.baseFt ?? 0));
  return known.find((c) => rank.indexOf(covers.get(c.cover)!) > 1) ?? known[0] ?? null;
}

/** When the report was made, else when it was read; null where neither can be told. */
export const madeAt = (w: AirportWeather): string | null => [w.at, w.readAt].find((t) => t !== null && !Number.isNaN(Date.parse(t))) ?? null;
export function isOld(w: AirportWeather, now: string): boolean {
  const at = madeAt(w);
  return !!w.old || at === null || Date.parse(now) - Date.parse(at) > pictureFresh * 60000;
}

/** The weather codes at the airport itself: what is nearby is in the words alone, and so is what nobody knows. */
export const codesOf = (r: WeatherReport) => r.weather.flatMap((code) => {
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
  if (r.clouds.some((c) => c.kind === 'CB')) return { word: 'cumulonimbus', icon: 'weather-storm' };
  if (most >= 0) return { word: coverWords[rank[most]], icon: 'cloud' };
  return isClear(w) ? { word: 'clear', icon: dark ? 'moon' : 'weather-sun' } : { word: null, icon: null };
}
