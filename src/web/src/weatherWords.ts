// A weather report in plain words. Only what the report holds is said, and nothing is worked out from it: a part that
// could not be read stays in the report's own words. What comes from outside is text and stays text.
import type { AirportWeather, WeatherReport } from './state.ts';
import { toolOf } from './tools.ts';
import { degreesText, formatNumber, formatTime } from './wire/format.ts';

const SIDES = ['north', 'north-east', 'east', 'south-east', 'south', 'south-west', 'west', 'north-west'];
export const sideOf = (deg: number) => SIDES[Math.round((((deg % 360) + 360) % 360) / 45) % 8];

/** "Wind from the south-west, 220°, 12 kt, gusts 22, swinging between 180° and 240°". Null where the report has no wind. */
export function windWords(r: WeatherReport): string | null {
  if (r.windKt === null) return null;
  const swing = r.swingFromDeg === null || r.swingToDeg === null ? '' : `, swinging between ${degreesText(r.swingFromDeg)} and ${degreesText(r.swingToDeg)}`;
  if (r.windKt === 0) return `No wind${swing}`;
  const gusts = `${r.gustKt === null ? '' : `, gusts ${r.gustKt}`}${swing}`;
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
  // A strong funnel cloud is one that reaches the ground.
  const tornado = sign === '+' && rest.startsWith('FC');
  if (tornado) parts[0] = 'a tornado or waterspout';
  const force = tornado ? '' : sign === '-' ? 'light ' : sign === '+' ? 'heavy ' : '';
  // "a heavy sandstorm", and a light funnel cloud is just one.
  if (parts[0]?.startsWith('a ') && force) parts[0] = rest.startsWith('FC') ? parts[0] : `a ${force}${parts[0].slice(2)}`;
  else if (parts.length) parts[0] = `${force}${how && how !== 'TS' && how !== 'SH' ? `${HOW[how]} ` : ''}${parts[0]}`;
  const what = parts.join(' and ');
  const near = sign === 'VC' ? ' nearby' : '';
  if (how === 'TS') return what ? `a thunderstorm with ${what}${near}` : `${sign === '+' ? 'a heavy' : 'a'} thunderstorm${near}`;
  if (how === 'SH') return what ? `${what} showers${near}` : `${force}showers${near}`;
  return `${what}${near}`;
}

const list = (parts: string[]) => (parts.length < 2 ? parts.join('') : `${parts.slice(0, -1).join(', ')} and ${parts.at(-1)}`);
const capital = (s: string) => s.charAt(0).toUpperCase() + s.slice(1);
const small = (s: string) => s.charAt(0).toLowerCase() + s.slice(1);
const metres = (m: number) => (m >= 5000 ? `${Math.floor(m / 1000)} km` : `${formatNumber(m)} m`);

const SIDE: Record<string, string> = { N: 'north', NE: 'north-east', E: 'east', SE: 'south-east', S: 'south', SW: 'south-west', W: 'west', NW: 'north-west' };
const toSide = (side: string | null) => (side === null ? '' : ` to the ${SIDE[side] ?? side}`);

function distance(r: WeatherReport): string | null {
  const m = r.visibilityM;
  if (m === null) return null;
  const side = toSide(r.visibilitySide);
  if (r.visibilityOrMore && m >= 10000) return `more than 10 km${side}`;
  return `${metres(m)}${r.visibilityOrMore ? ' or more' : ''}${side}`;
}

/** "6 km in light rain", "More than 10 km". A code nobody knows stays as it is written. */
export function visibilityWords(r: WeatherReport): string | null {
  const far = distance(r);
  const weather = list(r.weather.map((code) => codeWords(code) ?? code));
  if (far === null) return weather ? capital(weather) : null;
  return capital(weather ? `${far} in ${weather}` : far);
}

/** All of how far one sees: "6 km in light rain. Lowest 4,000 m to the north-east. Runway 18: 600 m along the runway, rising". */
export function sightWords(r: WeatherReport): string | null {
  const parts = [
    visibilityWords(r),
    r.noWeather ? 'No weather that matters' : null,
    r.lowestM === null ? null : `Lowest ${metres(r.lowestM)}${toSide(r.lowestSide)}`,
    ...r.runwayVisibility.map((v) => {
      const far = v.toMetres === null ? formatNumber(v.metres) : `${formatNumber(v.metres)} to ${formatNumber(v.toMetres)}`;
      return `Runway ${v.runway}: ${v.bound ? `${v.bound} than ` : ''}${far} m along the runway${v.tendency ? `, ${v.tendency}` : ''}`;
    }),
  ].filter(Boolean);
  return parts.length ? parts.join('. ') : null;
}

/** "Recent rain and thunderstorm". A code nobody knows stays as it is written. */
const recentWords = (r: WeatherReport) => (r.recent.length ? `Recent ${list(r.recent.map((code) => codeWords(code)?.replace(/^a /, '') ?? code))}` : null);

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

/** "12 °C, dew point 9 °C · QNH 1009 (29.80 inHg)": inches only where the report gives them. */
function airWords(r: WeatherReport): string | null {
  const air = [r.temperatureC === null ? null : temperatureWords(r.temperatureC), r.dewPointC === null ? null : `dew point ${temperatureWords(r.dewPointC)}`].filter(Boolean).join(', ');
  const qnh = r.qnhHpa === null ? null : `QNH ${r.qnhHpa}${r.qnhInHg === null ? '' : ` (${r.qnhInHg.toFixed(2)} inHg)`}`;
  return [capital(air), qnh].filter(Boolean).join(' · ') || null;
}

function shearWords(r: WeatherReport): string | null {
  if (r.windShearAll) return 'Wind shear reported: all runways';
  return r.windShear.length ? `Wind shear reported: ${r.windShear.length > 1 ? 'runways' : 'runway'} ${list(r.windShear)}` : null;
}

const MISSING: Record<WeatherReport['missing'][number], string> = { sides: 'visibility by direction', temperature: 'temperature', dewPoint: 'dew point', cloudKind: 'type of cloud' };
/** "Not measured: dew point, VV///". */
function notGivenWords(r: WeatherReport): string | null {
  const parts = [...r.missing.map((m) => MISSING[m]), ...(r.notGiven.length ? [r.notGiven.join(' ')] : [])];
  return parts.length ? `Not measured: ${parts.join(', ')}` : null;
}
/** The report's own words for what could not be read. `name`: METAR or ATIS, where the rest of it stands. */
const unreadWords = (r: WeatherReport, name: string) => (r.unread.length ? `${r.unread.join(' ')}${r.moreUnread ? `, and more in the ${name}` : ''}` : null);

/** "Next two hours: at times 3,000 m in rain showers". Only a METAR's trend without times of its own is known to be for two hours. */
function trendWords(r: WeatherReport, name: 'METAR' | 'ATIS'): string | null {
  const parts = r.trend.map((p) => {
    const said = [windWords(p.report), sightWords(p.report), cloudWords(p.report), notGivenWords(p.report)].flatMap((s) => (s ? [small(s)] : []));
    const lead = p.kind === 'becoming' ? 'becoming' : p.kind === 'tempo' ? `${p.chance === null ? '' : `${p.chance}% chance, `}at times` : `${p.chance}% chance of`;
    const times = [p.at && `at ${p.at}Z`, p.from && `from ${p.from}Z`, p.until && `until ${p.until}Z`].filter(Boolean).join(' ');
    return `${lead} ${[...said, unreadWords(p.report, name), times].filter(Boolean).join(', ')}`;
  });
  if (r.noChange) parts.unshift('no change that matters');
  const twoHours = name === 'METAR' && r.trend.every((p) => !p.at && !p.from && !p.until && p.report.unread.length === 0);
  return parts.length ? `${twoHours ? 'Next two hours' : 'Expected'}: ${parts.join('; ')}` : null;
}

/** "Automatic report. Remarks: in the METAR". The remarks differ by country and are not put into words. */
function aboutWords(r: WeatherReport, name: string): string | null {
  const kind = [r.corrected && 'corrected', r.special && 'special', r.automatic && 'automatic'].filter(Boolean).join(', ');
  return [kind && `${capital(kind)} report`, r.hasRemarks && `Remarks: in the ${name}`].filter(Boolean).join('. ') || null;
}

export const approachWords = (r: WeatherReport) => (r.approaches.length ? `${r.approaches.join(' or ')} approach` : null);

/** Whether it comes from a weather program, which gives the airports' own reports. */
const fromProgram = (w: AirportWeather) => !!w.source && w.source !== 'atis' && w.source !== 'sim';

/** "ATIS K, 21:45Z", "Active Sky, 21:57Z", "The sim, at your aircraft". Null without a report. */
export function sourceWords(w: AirportWeather): string | null {
  const at = w.at ? `, ${formatTime(w.at)}` : '';
  return w.source === 'atis' ? `ATIS${w.letter ? ` ${w.letter}` : ''}${at}`
    : w.source === 'sim' ? 'The sim, at your aircraft' : w.source ? `${toolOf(w.source).name}${at}` : null;
}

/** "The sim's weather differs: 230°, QNH 1009". */
export function differsWords(w: AirportWeather): string | null {
  const d = w.differs;
  if (!d) return null;
  const wind = d.windKt === null ? null : d.windFromDeg === null ? `wind ${d.windKt} kt` : `${degreesText(d.windFromDeg)} ${d.windKt} kt`;
  const parts = [wind, d.qnhHpa === null ? null : `QNH ${d.qnhHpa}`].filter(Boolean);
  return parts.length ? `The sim's weather differs: ${parts.join(', ')}` : null;
}

export interface WeatherRow {
  key: 'runway' | 'wind' | 'visibility' | 'recent' | 'clouds' | 'temperature' | 'approach' | 'shear' | 'trend' | 'about' | 'notGiven' | 'unread';
  icon: string; text: string;
}
export interface WeatherCardView {
  title: string;
  source: string | null;
  /** The ATIS letter as a badge, and the one before it for a while. */
  letter: string | null; was: string | null;
  rows: WeatherRow[];
  /** What stands under the picture, over the whole width: wind shear, what comes next and what the report is. */
  more: WeatherRow[];
  /** At most three layers with a height, the lowest first. */
  sky: { cover: string; baseFt: number }[];
  differs: string | null;
  original: string | null;
  /** What that text is: the name of its press. */
  originalName: 'METAR' | 'ATIS';
  /** Without a report: what is said in its place, and why. */
  none: { title: string; why: string | null } | null;
}

/** What the open leg shows already and is no weather is left out of the card. The weather always stands here whole. */
export type Told = ('runway' | 'approach')[];

export function weatherCard(w: AirportWeather, told: Told, runway: string | null = null): WeatherCardView {
  // Without a report the text is that of an ATIS that gives no weather.
  const name = fromProgram(w) ? 'METAR' as const : 'ATIS' as const;
  const base = { title: `Weather at ${w.icao}`, source: sourceWords(w), letter: w.source === 'atis' ? w.letter : null, was: w.source === 'atis' ? w.was : null, differs: differsWords(w), original: w.text, originalName: name };
  const r = w.report;
  if (!r) return { ...base, rows: [], more: [], sky: [], none: { title: `No weather report for ${w.icao}`, why: w.why } };
  const rows: WeatherRow[] = [], more: WeatherRow[] = [];
  const row = (to: WeatherRow[], key: WeatherRow['key'], icon: string, text: string | null) => { if (text) to.push({ key, icon, text }); };
  const approach = approachWords(r);
  if (!told.includes('runway')) row(rows, 'runway', 'runway', [runway && `Runway ${runway}`, approach].filter(Boolean).join(', '));
  row(rows, 'wind', 'wind', windWords(r));
  row(rows, 'visibility', 'eye', sightWords(r));
  row(rows, 'recent', 'clock', recentWords(r));
  row(rows, 'clouds', 'cloud', cloudWords(r));
  row(rows, 'temperature', 'thermometer', airWords(r));
  // Where the runway stands in the open leg and the approach does not.
  row(rows, 'approach', 'stage-approach', [told.includes('runway') && !told.includes('approach') ? approach : null, r.transitionLevel === null ? null : `Transition level ${r.transitionLevel}`].filter(Boolean).join('. '));
  row(more, 'shear', 'wind', shearWords(r));
  row(more, 'trend', 'arrow-right', trendWords(r, name));
  row(more, 'about', 'info', aboutWords(r, name));
  row(more, 'notGiven', 'unknown', notGivenWords(r));
  row(more, 'unread', 'file', unreadWords(r, name));
  const sky = r.clouds.flatMap((c) => (c.baseFt === null ? [] : [{ cover: c.cover, baseFt: c.baseFt }])).sort((a, b) => a.baseFt - b.baseFt).slice(0, 3);
  return { ...base, rows, more, sky, none: null };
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
