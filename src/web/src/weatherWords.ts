// A weather report in plain words. Only what the report holds is said, and nothing is worked out from it: a part that
// could not be read stays in the report's own words. What comes from outside is text and stays text.
import type { AirportWeather, WeatherReport } from './state.ts';
import { degreesText, formatNumber, formatTime } from './viewModel.ts';

const SIDES = ['north', 'north-east', 'east', 'south-east', 'south', 'south-west', 'west', 'north-west'];
export const sideOf = (deg: number) => SIDES[Math.round((((deg % 360) + 360) % 360) / 45) % 8];

/** "Wind from the south-west, 220°, 12 kt, gusts 22". Null where the report has no wind. */
export function windWords(r: WeatherReport): string | null {
  if (r.windKt === null) return null;
  if (r.windKt === 0) return 'No wind';
  const gusts = r.gustKt === null ? '' : `, gusts ${r.gustKt}`;
  if (r.windFromDeg === null) return `${r.windVariable ? 'Wind from changing directions' : 'Wind'}, ${r.windKt} kt${gusts}`;
  return `Wind from the ${sideOf(r.windFromDeg)}, ${degreesText(r.windFromDeg)}, ${r.windKt} kt${gusts}`;
}

const WHAT: Record<string, string> = {
  DZ: 'drizzle', RA: 'rain', SN: 'snow', SG: 'snow grains', IC: 'ice crystals', PL: 'ice pellets', GR: 'hail', GS: 'small hail',
  BR: 'mist', FG: 'fog', FU: 'smoke', VA: 'volcanic ash', DU: 'dust', SA: 'sand', HZ: 'haze', PO: 'dust whirls', SQ: 'squalls',
  FC: 'a funnel cloud', SS: 'a sandstorm', DS: 'a dust storm', UP: 'unknown precipitation',
};
const HOW: Record<string, string> = { MI: 'shallow', PR: 'partial', BC: 'patches of', DR: 'low drifting', BL: 'blowing', FZ: 'freezing' };

/** One weather code in words: "light rain", "a thunderstorm with heavy rain". Null for one nobody knows. */
export function codeWords(code: string): string | null {
  const m = /^(\+|-|VC)?(MI|PR|BC|DR|BL|SH|TS|FZ)?((?:[A-Z]{2})*)$/.exec(code);
  if (!m) return null;
  const [, sign, how, rest] = m;
  const parts = (rest.match(/../g) ?? []).map((p) => WHAT[p]);
  if (parts.some((p) => !p) || (!how && parts.length === 0)) return null;
  const what = parts.join(' and ');
  const force = sign === '-' ? 'light ' : sign === '+' ? 'heavy ' : '';
  const near = sign === 'VC' ? ' nearby' : '';
  if (how === 'TS') return what ? `a thunderstorm with ${force}${what}${near}` : `${sign === '+' ? 'a heavy' : 'a'} thunderstorm${near}`;
  if (how === 'SH') return what ? `${force}${what} showers${near}` : `${force}showers${near}`;
  return `${force}${how ? `${HOW[how]} ` : ''}${what}${near}`;
}

const list = (parts: string[]) => (parts.length < 2 ? parts.join('') : `${parts.slice(0, -1).join(', ')} and ${parts.at(-1)}`);
const capital = (s: string) => s.charAt(0).toUpperCase() + s.slice(1);

function distance(r: WeatherReport): string | null {
  const m = r.visibilityM;
  if (m === null) return null;
  if (r.visibilityOrMore && m >= 10000) return 'more than 10 km';
  const text = m >= 5000 ? `${Math.floor(m / 1000)} km` : `${formatNumber(m)} m`;
  return r.visibilityOrMore ? `${text} or more` : text;
}

/** "6 km in light rain", "More than 10 km". A code nobody knows stays as it is written. */
export function visibilityWords(r: WeatherReport): string | null {
  const far = distance(r);
  const weather = list(r.weather.map((code) => codeWords(code) ?? code));
  if (far === null) return weather ? capital(weather) : null;
  return capital(weather ? `${far} in ${weather}` : far);
}

const COVER: Record<string, string> = { FEW: 'few clouds', SCT: 'scattered clouds', BKN: 'broken cloud', OVC: 'overcast', VV: 'sky hidden' };
const KIND: Record<string, string> = { CB: 'storm cloud', TCU: 'towering cloud' };

/** "Broken cloud at 1,800 ft, overcast at 4,000". */
export function cloudWords(r: WeatherReport): string | null {
  if (r.clouds.length === 0) return r.noClouds ? 'No clouds that matter' : null;
  return capital(r.clouds.map((c, i) => [
    COVER[c.cover] ?? c.cover, c.kind && KIND[c.kind] ? ` with ${KIND[c.kind]}` : '',
    c.baseFt === null ? '' : `${c.cover === 'VV' ? ' above' : ' at'} ${formatNumber(c.baseFt)}${i ? '' : ' ft'}`,
  ].join('')).join(', '));
}

/** Below zero the sign is the thermometer's own. */
export const temperatureWords = (c: number) => `${Math.round(c)} °C`.replace('-0 ', '0 ');

export const approachWords = (r: WeatherReport) => (r.approaches.length ? `${r.approaches.join(' or ')} approach` : null);

/** "ATIS K, 21:45Z", "Active Sky, 21:57Z", "The sim, at your aircraft". Null without a report. */
export function sourceWords(w: AirportWeather): string | null {
  const at = w.at ? `, ${formatTime(w.at)}` : '';
  return w.source === 'atis' ? `ATIS${w.letter ? ` ${w.letter}` : ''}${at}` : w.source === 'activeSky' ? `Active Sky${at}`
    : w.source === 'sim' ? 'The sim, at your aircraft' : null;
}

/** "The sim's weather differs: 230°, QNH 1009". */
export function differsWords(w: AirportWeather): string | null {
  const d = w.differs;
  if (!d) return null;
  const wind = d.windKt === null ? null : d.windFromDeg === null ? `wind ${d.windKt} kt` : `${degreesText(d.windFromDeg)} ${d.windKt} kt`;
  const parts = [wind, d.qnhHpa === null ? null : `QNH ${d.qnhHpa}`].filter(Boolean);
  return parts.length ? `The sim's weather differs: ${parts.join(', ')}` : null;
}

export interface WeatherRow { key: 'runway' | 'wind' | 'visibility' | 'clouds' | 'temperature' | 'approach' | 'unread'; icon: string; text: string }
export interface WeatherCardView {
  title: string;
  source: string | null;
  /** The ATIS letter as a badge, and the one before it for a while. */
  letter: string | null; was: string | null;
  rows: WeatherRow[];
  /** At most three layers with a height, the lowest first. */
  sky: { cover: string; baseFt: number }[];
  differs: string | null;
  original: string | null;
  /** Without a report: what is said in its place, and why. */
  none: { title: string; why: string | null } | null;
}

/** What the open leg shows already is left out of the card. */
export type Told = ('wind' | 'temperature' | 'qnh' | 'runway' | 'approach')[];

export function weatherCard(w: AirportWeather, told: Told, runway: string | null = null): WeatherCardView {
  const base = { title: `Weather at ${w.icao}`, source: sourceWords(w), letter: w.source === 'atis' ? w.letter : null, was: w.source === 'atis' ? w.was : null, differs: differsWords(w), original: w.text };
  const r = w.report;
  if (!r) return { ...base, rows: [], sky: [], none: { title: `No weather report for ${w.icao}`, why: w.why } };
  const rows: WeatherRow[] = [];
  const row = (key: WeatherRow['key'], icon: string, text: string | null) => { if (text) rows.push({ key, icon, text }); };
  const approach = approachWords(r);
  if (!told.includes('runway')) row('runway', 'runway', [runway && `Runway ${runway}`, approach].filter(Boolean).join(', '));
  if (!told.includes('wind')) row('wind', 'wind', windWords(r));
  row('visibility', r.weather.length ? 'rain' : 'eye', visibilityWords(r));
  row('clouds', 'cloud', cloudWords(r));
  const qnh = told.includes('qnh') || r.qnhHpa === null ? null : `QNH ${r.qnhHpa}`;
  row('temperature', 'thermometer', [told.includes('temperature') || r.temperatureC === null ? null : temperatureWords(r.temperatureC), qnh].filter(Boolean).join(' · '));
  // Where the runway stands in the open leg and the approach does not.
  if (told.includes('runway') && !told.includes('approach')) {
    row('approach', 'stage-approach', [approach, r.transitionLevel === null ? null : `Transition level ${r.transitionLevel}`].filter(Boolean).join('. '));
  }
  row('unread', 'file', r.unread.join(' '));
  const sky = r.clouds.flatMap((c) => (c.baseFt === null ? [] : [{ cover: c.cover, baseFt: c.baseFt }])).sort((a, b) => a.baseFt - b.baseFt).slice(0, 3);
  return { ...base, rows, sky, none: null };
}

/** The part of a wind along a direction: above 0 from ahead. Both degrees must be of one kind, true or magnetic. */
export const alongKt = (fromDeg: number, kt: number, trackDeg: number) => Math.round(kt * Math.cos(((fromDeg - trackDeg) * Math.PI) / 180));

/** "38 kt on the nose", "12 kt from behind". */
export function noseWords(fromDeg: number, kt: number, trackDeg: number): string {
  const along = alongKt(fromDeg, kt, trackDeg);
  return along < 0 ? `${-along} kt from behind` : `${along} kt on the nose`;
}

/** A rough direction for a picture's words: "from ahead and left". */
export function roughly(fromDeg: number, headingDeg: number): string {
  const off = ((((fromDeg - headingDeg) % 360) + 540) % 360) - 180;
  const along = Math.abs(off) <= 75 ? 'ahead' : Math.abs(off) >= 105 ? 'behind' : null;
  const side = off < 0 ? 'left' : 'right';
  const a = Math.abs(off);
  if (!along) return `from the ${side}`;
  const aside = along === 'ahead' ? a : 180 - a;
  return aside <= 10 ? `from ${along}` : aside <= 25 ? `from ${along} and a little ${side}` : `from ${along} and ${side}`;
}
