// What the forecast has for the landing beside the report of now: only where it is something else. The words for how sure it is are the
// forecast's own, and cloud that comes only at times does not reach the page at all.
import type { AirportWeather, WeatherReport } from '../state.ts';
import { formatNumber } from '../wire/format.ts';
import { codesOf, covers, isClear, mostly, type Cover } from './weather.ts';

/** Whether it comes from a weather program, which gives the airports' own reports. */
export const fromProgram = (w: AirportWeather): boolean => !!w.source && w.source !== 'atis' && w.source !== 'sim';

/** So many feet between two bases are another height. */
const OTHER = 300;
const NONE = 'none significant', cloudWords: Record<Cover, string> = { few: 'few', scattered: 'scattered', broken: 'broken', overcast: 'overcast', hidden: 'sky obscured' };
const most = (cover: Cover | 'none') => cover === 'broken' || cover === 'overcast' || cover === 'hidden';

/** "1,400", "broken, 1,400", "overcast": what is other cloud. Null where it is the same, or where one of both is not told. */
function cloudThen(w: AirportWeather, r: WeatherReport): string | null {
  const { cloudCover, cloudBaseFt: base } = w.atLanding!, one = mostly(r);
  const then = cloudCover === 'none' ? 'none' : covers.get(cloudCover ?? ''), now = one ? covers.get(one.cover)! : isClear(w) || r.noClouds ? 'none' : null;
  if (!then || !now) return null;
  const word = then === 'none' ? NONE : cloudWords[then];
  if (base === null || !most(then)) return then === now ? null : word;
  if (!most(now) || (then === 'hidden' && now !== then)) return `${word}, ${formatNumber(base)}`;
  if (one!.baseFt !== null && Math.abs(one!.baseFt - base) >= OTHER) return formatNumber(base);
  return then === now ? null : word;
}

type Rain = 'light' | 'moderate' | 'heavy';
const rainWords: Record<Rain, string> = { light: 'light rain', moderate: 'rain', heavy: 'heavy rain' };
function rainOf(r: WeatherReport): Rain | null {
  const falls = codesOf(r).filter((c) => c.what.some((x) => x === 'RA' || x === 'DZ'));
  return !falls.length ? null : falls.some((c) => c.sign === '+') ? 'heavy' : falls.some((c) => c.sign !== '-') ? 'moderate' : 'light';
}
const sure = { expected: ' at landing', atTimes: ' at times at landing', possible: ' possible at landing' };

/** `cloud`: what follows "then" beside the cloud, "1,400" or "rain, 1,400". `weather`: "thunderstorms possible at landing". Each says only what the report does not, and once. */
export function thenOf(w: AirportWeather, r: WeatherReport): { cloud: string | null; weather: string | null } | null {
  const f = w.atLanding;
  if (!f) return null;
  const cloud = cloudThen(w, r), storms = f.storms !== 'none';
  if (storms && !codesOf(r).some((c) => c.how === 'TS')) return { cloud, weather: `thunderstorms${sure[f.storms as keyof typeof sure]}` };
  // The rain of a storm is the storm's.
  if (storms || !f.rain || !f.rainHow || f.rain === rainOf(r)) return { cloud, weather: null };
  return cloud && f.rainHow === 'expected' ? { cloud: `${rainWords[f.rain]}, ${cloud}`, weather: null } : { cloud, weather: `${rainWords[f.rain]}${sure[f.rainHow]}` };
}
