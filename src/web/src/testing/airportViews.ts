// A flight with other light and other weather at its airports than the pinned answers have. All of it is invented.
import type { AirportWeather, Snapshot, WeatherReport } from '../state.ts';
import { load } from './snapshots.ts';

/** The sim's clock so many hours beside the real one. */
export function simOff(s: Snapshot, hours: number): Snapshot {
  Object.assign(s.values.simTime, { value: new Date(Date.parse(s.now) + hours * 3600000).toISOString(), state: 'ok' });
  return s;
}
/** The arrival with another report. */
export function reported(s: Snapshot, report: Partial<WeatherReport>, more: Partial<AirportWeather> = {}): Snapshot {
  const w = s.flight!.weather!.arrival!;
  Object.assign(w, more);
  Object.assign(w.report!, { weather: [], clouds: [], noClouds: false }, report);
  return s;
}
const cruise = () => load('vatsim-cruise');
/** With the landing in the picture, and so its weather. */
const descent = () => load('vatsim-descent');
export const airportViews = {
  sunset: () => simOff(cruise(), 10.4),
  night: () => simOff(cruise(), 14),
  sunrise: () => simOff(cruise(), -3.95),
  clear: () => reported(cruise(), { noClouds: true }, { differs: { windFromDeg: 230, windKt: 9, qnhHpa: 1009 } }),
  snow: () => reported(descent(), { weather: ['+SN'], visibilityM: 800, visibilityOrMore: false, clouds: [{ cover: 'OVC', baseFt: 1200, kind: null }] }),
  fog: () => reported(descent(), { weather: ['FG'], visibilityM: 600, visibilityOrMore: false, clouds: [{ cover: 'OVC', baseFt: 200, kind: null }] }),
  storms: () => { const s = reported(descent(), { weather: ['+TSRA'], visibilityM: 3000, visibilityOrMore: false, clouds: [{ cover: 'OVC', baseFt: 2500, kind: 'CB' }] }); s.flight!.warning = { kind: 'storms', near: 'XAAAD', fromNm: 20, toNm: 60, text: 'Thunderstorms' }; return s; },
  old: () => { const s = cruise(); Object.assign(s.flight!.weather!.arrival!, { at: '2026-01-10T08:50:00+00:00', old: true }); return s; },
  none: () => { const s = cruise(); Object.assign(s.flight!.weather!.arrival!, { source: null, at: null, readAt: null, report: null, text: null, letter: null, why: 'The report is not read yet.' }); return s; },
} satisfies Record<string, () => Snapshot>;
