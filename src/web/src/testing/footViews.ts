// The airports of the foot, told in every way: Zulu alone, a new letter, no network, a forecast that is the weather of now, the report as it was sent,
// and a report that has everything a report can have. All of it is invented.
import type { AirportWeather, Snapshot, WeatherReport } from '../state.ts';
import { reported, simOff } from './airportViews.ts';
import { load } from './snapshots.ts';

export type Modes = { from?: 'brief' | 'metar'; to?: 'brief' | 'metar' };
const arrival = (s: Snapshot): AirportWeather => s.flight!.weather!.arrival!;
const cruise = () => load('vatsim-cruise');

/** Every part of a report that has words of its own. */
export function wholeReport(s: Snapshot): Snapshot {
  const w = arrival(s), empty: WeatherReport = { ...w.report!, windFromDeg: null, windKt: null, gustKt: null, visibilityM: null, visibilityOrMore: false, weather: [], clouds: [], temperatureC: null, dewPointC: null, qnhHpa: null, approaches: [], transitionLevel: null };
  return reported(s, {
    windFromDeg: 290, windKt: 12, gustKt: 22, swingFromDeg: 250, swingToDeg: 320, visibilityM: 6000, visibilityOrMore: false, lowestM: 1200, lowestSide: 'SW', weather: ['-SHRA', 'BR'], recent: ['TS'],
    runwayVisibility: [{ runway: '34', metres: 600, toMetres: null, bound: null, tendency: 'rising' }],
    clouds: [{ cover: 'FEW', baseFt: 800, kind: null }, { cover: 'BKN', baseFt: 1800, kind: null }], temperatureC: 7, dewPointC: 5, qnhHpa: 1012, qnhInHg: 29.88, windShear: ['34'], transitionLevel: 70,
    trend: [{ kind: 'tempo', chance: null, at: null, from: null, until: null, report: { ...empty, visibilityM: 3000, weather: ['TSRA'], clouds: [{ cover: 'BKN', baseFt: 1000, kind: 'CB' }] } }],
    automatic: true, hasRemarks: true, missing: ['cloudKind'], notGiven: ['//////'], unread: ['R34/290195'],
  }, { was: 'J', text: 'XEXB 100950Z AUTO 29012G22KT 250V320 6000 1200SW R34/0600U -SHRA BR FEW008 BKN018////// 07/05 Q1012 A2988 RETS WS R34 R34/290195 TEMPO 3000 TSRA BKN010CB RMK EXAMPLE' });
}
/** Longer than any report wayPoint has read. */
export const LONG = `XEXB INFORMATION K. 0950Z. ${Array.from({ length: 6 }, (_, i) => `TAXIWAY ${'ABCDEF'[i]} CLOSED BETWEEN STAND ${i + 10} AND STAND ${i + 20}, EXPECT DELAYS AND FOLLOW THE MARSHALLER.`).join(' ')} LANDING RUNWAY 34. ILS RWY 34. 22012G22KT 9999 -SHRA SCT018CB BKN030 07/04 Q1012.`;

type Views = Record<string, () => [Snapshot, boolean, Modes?]>;
export const footViews = {
  /** Before the flight, without a plan: the arrival's zone is not known. */
  noplan: () => [load('prepare'), false],
  /** Before the flight, with a plan and the network: all that a block can say. */
  plan: () => { const s = load('vatsim-ready'), w = arrival(s); w.was = 'J'; w.report!.transitionLevel = 70; return [s, false]; },
  letter: () => { const s = cruise(); arrival(s).was = 'J'; return [simOff(s, 8), false]; },
  /** Flown without a network: the same report has no letter. */
  offline: () => { const s = cruise(); s.flight!.network = null; s.flight!.atc = undefined; return [s, false]; },
  /** The forecast has what the report has. */
  same: () => { const s = cruise(); Object.assign(arrival(s).atLanding!, { storms: 'none', rain: 'light', rainHow: 'expected', cloudCover: 'BKN', cloudBaseFt: 2900 }); return [s, false]; },
  whole: () => [wholeReport(cruise()), false],
  metar: () => [wholeReport(cruise()), false, { to: 'metar' }],
  long: () => { const s = cruise(); arrival(s).text = LONG; return [s, false, { from: 'metar', to: 'metar' }]; },
} satisfies Views;
