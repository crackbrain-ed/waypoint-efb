// The list behind an airport's name: where its report is from and how old it is, all that the report says, in the sentences of today, and the
// brief for that airport. Wind shear stands first, as a caution.
import { briefBox } from '../brief.ts';
import type { AirportWeather, BriefLine, Snapshot } from '../state.ts';
import { weatherCard, type WeatherRow } from '../weatherWords.ts';
import { formatAge, formatTime } from '../wire/format.ts';
import { nameOf } from '../wire/names.ts';
import { live } from '../wire/select.ts';
import type { End } from './runway.ts';
import type { StageSentence } from './sentence.ts';
import { madeAt } from './weather.ts';
import { ofpOf, type Ofp } from './ways.ts';

export interface AirportList { title: string; rows: { wire?: string; label: string; text?: string; tag?: string; tone?: 'caution'; icon?: string }[]; /** The address of the printed plan, where the flight brief stands. */ ofp?: Ofp }
type Rows = AirportList['rows'];

const parts: Record<string, string> = {
  departure: 'Departure', cruise: 'Cruise', warnings: 'On the route', arrival: 'Arrival', runway: 'Runway', crosswind: 'Runway', fuel: 'Fuel', alternate: 'Alternate', landing: 'Landing', stable: 'Approach', times: 'Times',
};
/** A line of the core, whole. The name of its part stands before it once. */
function briefLine(line: BriefLine): { wire: string; label: string; text: string } {
  const label = parts[line.id] ?? 'Briefing', text = `${line.before ?? ''}${line.strong ?? ''}${line.text}`.trim();
  return { wire: 'wx.brief', label, text: text.startsWith(`${label}: `) ? text.slice(label.length + 2).replace(/^./, (c) => c.toUpperCase()) : text };
}
/** The brief of today, with every warning on the route and not only the first ones, as text or as figures, as the pilot has it in More. It stands with the airport it is about. */
function briefRows(s: Snapshot, end: End): Rows {
  const box = briefBox(s, []);
  if (!box || (box.title === 'Flight briefing' ? 'from' : 'to') !== end) return [];
  const rows = box.lines ? box.lines.flatMap((l) => [briefLine(l), ...(l.more ?? []).map((text) => ({ wire: 'wx.brief', label: 'Also on the route', text }))]) : box.rows.map((r) => ({ wire: 'wx.brief', label: r.label, text: String(r.value ?? '') }));
  return rows.length ? [...rows, ...(box.foot ? [{ wire: 'wx.brief', label: 'Briefing read from', text: box.foot }] : [])] : [];
}

/** The first line of the brief, for a stage that has nothing to say. One that warns is a caution there too. */
export function briefSentence(s: Snapshot): StageSentence | null {
  const line = (live.brief(s) ?? [])[0], text = line && `${line.before ?? ''}${line.strong ?? ''}${line.text}`.trim();
  return text ? { tone: line.warn ? 'caution' : 'plain', icon: line.warn ? (/thunderstorms/i.test(text) ? 'weather-storm' : 'turbulence') : 'note', text: text[0].toUpperCase() + text.slice(1) } : null;
}

const said: Partial<Record<WeatherRow['key'], [wire: string, label: string]>> = {
  wind: ['foot.wind', 'Wind'], visibility: ['foot.vis', 'Visibility'], recent: ['foot.said', 'Before the report'], clouds: ['foot.cloud', 'Cloud'], temperature: ['foot.temp', 'Temperature'], approach: ['foot.rwy', 'Approach'],
  about: ['foot.said', 'Kind of report'], unread: ['foot.said', 'Not read, as it was sent'],
};
/** What stands before a sentence with a colon is its label. */
const split = (wire: string, text: string): Rows[number] => { const at = text.indexOf(': '); return { wire, label: text.slice(0, at), text: text.slice(at + 2) }; };
/** Every sentence there is for a report, one row each. */
function reportRows(w: AirportWeather): Rows {
  const { rows, more } = weatherCard(w, ['runway']);
  return [...rows, ...more].flatMap(({ key, text }): Rows => {
    if (key === 'shear') return [];
    if (key === 'temperature') return text.split(' · ').flatMap((t) => {
      const [, qnh] = /^QNH (.*)$/.exec(t) ?? [];
      // Without the inches it is the figure of the foot.
      return qnh === undefined ? [{ wire: said.temperature![0], label: said.temperature![1], text: t }] : w.report!.qnhInHg === null ? [] : [{ wire: 'foot.qnh.inhg', label: 'QNH', text: qnh }];
    });
    const [wire, label] = said[key] ?? [];
    return [wire && label ? { wire, label, text } : split('foot.said', text)];
  });
}
export const shearOf = (w: AirportWeather): string | null => weatherCard(w, ['runway']).more.find((r) => r.key === 'shear')?.text ?? null;
function shearRow(w: AirportWeather): Rows {
  const text = shearOf(w);
  return text ? [{ ...split('foot.said', text), tag: 'caution', tone: 'caution', icon: 'wind' }] : [];
}
/** The part of the wind across the runway, as the core gives it: with its gusts and the side it comes from. */
function acrossRow(w: AirportWeather): Rows {
  if (w.acrossKt === undefined) return [];
  const text = w.acrossSide ? `${w.acrossKt} kt from the ${w.acrossSide}${w.acrossGustKt === undefined ? '' : `, gusts ${w.acrossGustKt}`}` : 'none';
  return [{ wire: 'foot.wind', label: 'Crosswind', text }];
}

const sourceOf = (w: AirportWeather): string | null =>
  (w.source === 'atis' ? `ATIS${w.letter ? ` ${w.letter}` : ''}${w.was ? `, was ${w.was}` : ''}` : w.source === 'sim' ? 'the sim, at your aircraft' : w.source ? nameOf(w.source) : null);
export function listOf(s: Snapshot, end: End, w: AirportWeather, name: string | null, lost: boolean, forecast: string | null = null): AirportList {
  const now = live.now(s), source = sourceOf(w), at = madeAt(w), brief = briefRows(s, end);
  // The brief for the arrival says both with more: when it comes, and on which runway.
  const forecastTold = forecast !== null && brief.length > 0 && (live.brief(s) ?? []).some((l) => l.id === 'arrival' && `${l.strong ?? ''}${l.text}`.toLowerCase().includes(/rain|thunderstorms/.exec(forecast)![0]));
  const acrossTold = brief.some((r) => /crosswind/i.test(`${r.label} ${r.text}`));
  return {
    title: name ? `${w.icao}, ${name}` : w.icao,
    rows: [
      ...shearRow(w),
      ...(w.report ? [] : [{ wire: 'more.why', label: 'No weather report', text: w.why ?? '' }]),
      ...(source ? [{ wire: 'wx.source', label: 'Weather read from', text: source }] : []),
      ...(source && at ? [{ wire: 'wx.source', label: w.at ? 'Report of' : 'Read', text: lost ? formatTime(at) : `${formatTime(at)}, ${formatAge(at, now)}` }] : []),
      ...(forecast && !forecastTold ? [{ wire: 'foot.then', label: 'At landing', text: forecast.replace(/^./, (c) => c.toUpperCase()) }] : []),
      ...brief, ...reportRows(w), ...(acrossTold ? [] : acrossRow(w)),
    ],
    ...(end === 'from' && ofpOf(s) && { ofp: ofpOf(s)! }),
  };
}
