// What the tab Aircraft and the page of one type are drawn from in their tests, their scene and the check of the maps: invented flights on
// types with a limit of their own and with the general one. The cards are worked out from the flights as the core does it.
import type { Figure, Insights, LandingLimit, LogRow, TypeCard } from '../state.ts';
import { openLogbook, settle } from './logbook.ts';
import { historyAt } from './logbookViews.ts';
import { load, loadDebrief, loadInsights } from './snapshots.ts';

const middle = (values: number[]) => { const v = [...values].sort((a, b) => a - b); return v.length ? (v[(v.length - 1) >> 1] + v[v.length >> 1]) / 2 : null; };
const told = (values: (number | null)[], of: (some: number[]) => number | null): Figure => { const some = values.filter((v) => v !== null); return { value: some.length ? of(some) : null, counted: some.length, of: values.length }; };
const total = (some: number[]) => some.reduce((a, b) => a + b, 0);
const GENERAL: LandingLimit = { g: 1.75, source: 'The Aeronautical Journal: a typical limit for a large airliner', quality: 'general', general: true };
const own = (g: number, quality: LandingLimit['quality'] = 'good'): LandingLimit => ({ g, source: 'Example Safety Digest', quality, general: false });
const LIMITS: Record<string, LandingLimit> = { XTWN: own(2.2), XPRP: own(2.2, 'official'), B738: own(2.2), B77W: own(1.9, 'weak') };
const limitOf = (key: string) => LIMITS[key] ?? GENERAL;

const groups = <T>(rows: readonly LogRow[], key: (r: LogRow) => T) => [...new Set(rows.map(key))].map((k) => rows.filter((r) => key(r) === k));
/** The cards of the types in a logbook, newest flight first, as LogbookQueries.Types gives them. */
export function cardsOf(logbook: readonly LogRow[], band: Insights['band']): TypeCard[] {
  const flown = [...logbook].reverse(), inBand = (rate: number) => rate >= band.from && rate <= band.to;
  return groups(flown, (r) => r.aircraft ?? '').map((rows): TypeCard => {
    const key = rows[0].aircraft ?? '', last = rows.slice(-20), rated = rows.filter((r) => r.rate !== null);
    return {
      key, name: key || null, flights: rows.length, firstFlown: rows[0].date, lastFlown: rows.at(-1)!.date, blockMinutes: told(rows.map((r) => r.blockMinutes), total), rate: told(rows.map((r) => r.rate), middle),
      stable: { stable: last.filter((r) => r.stable1000).length, judged: last.filter((r) => r.stable1000 !== null).length, cantTell: last.filter((r) => r.stable1000 === null).length }, fuelReason: 'fuelUnproven',
      rates: rated.map((r) => ({ rate: r.rate!, inBand: inBand(r.rate!) })), g: told(rows.map((r) => r.g), middle), landings: rows.flatMap((r) => (r.g === null ? [] : [{ g: r.g, word: r.word! }])), limit: limitOf(key),
      airframes: groups(rows, (r) => r.registration).map((a) => ({ registration: a[0].registration, flights: a.length, blockMinutes: told(a.map((r) => r.blockMinutes), total), rate: told(a.map((r) => r.rate), middle), lastFlown: a.at(-1)!.date })).sort((a, b) => b.flights - a.flights),
      trend: { of: rows.length, points: rated.slice(-20).map((r, i, all) => ({ id: r.id, date: r.date, rate: r.rate!, inBand: inBand(r.rate!), median: null, latest: i === all.length - 1, best: false, g: r.g, word: r.word })) },
    };
  }).sort((a, b) => b.flights - a.flights || b.lastFlown.localeCompare(a.lastFlown));
}

const wave = (i: number, x: number) => Math.sin(i * 2.4 + x * 0.9) * 0.6 + Math.sin(i * 5.1 + x * 0.37) * 0.4;
interface Flown { type: string | null; many: number; g: number; wide: number; frames: (string | null)[]; every: number }
/** A logbook with so many flights on each type, the newest of the first type last night. */
export function logbookOf(all: readonly Flown[], change: (rows: LogRow[]) => void = () => {}): Insights {
  const view = loadInsights('full'), row = view.logbook[0], start = Date.parse('2026-01-10T00:00:00Z');
  const rows = all.flatMap(({ type, many, g, wide, frames, every }, t) => Array.from({ length: many }, (_, i): LogRow => {
    const landed = +(g + wave(i, t * 3 + 1) * wide).toFixed(2), limit = limitOf(type ?? '').g;
    return {
      ...row, id: `t${t}f${i}`, date: new Date(start - (i * every + t * 9) * 86_400_000).toISOString().slice(0, 10), aircraft: type, registration: frames[i % 5 < 3 ? 0 : frames.length - 1], callsign: 'XAMPLE1', blockMinutes: 84 + ((i * 17) % 60),
      g: landed, word: landed >= limit ? 'hard' : landed > 1.5 ? 'firm' : landed >= 1.2 ? 'good' : 'soft', gReason: null, rate: Math.round((landed - 1) * 600 + 25), stable1000: i % 6 !== 4, stable500: true,
    };
  })).sort((a, b) => b.date.localeCompare(a.date) || a.id.localeCompare(b.id));
  change(rows);
  const latest = loadDebrief('scored');
  Object.assign(latest, { id: rows[0].id, aircraft: rows[0].aircraft });
  Object.assign(latest.plan!.fuel, { burnKg: 2480 });
  return { ...view, now: '2026-01-10T09:50:00+00:00', today: '2026-01-10', flights: rows.length, unreadable: 0, imported: null, logbook: rows, types: cardsOf(rows, view.band), home: { ...view.home, latest } };
}

const TWIN: Flown = { type: 'XTWN', many: 34, g: 1.29, wide: 0.24, frames: ['XX-AAA', 'XX-AAB'], every: 6 }, PROP: Flown = { type: 'XPRP', many: 9, g: 1.23, wide: 0.1, frames: ['XX-BBA'], every: 21 }, JET: Flown = { type: 'XTRI', many: 5, g: 1.4, wide: 0.26, frames: ['XX-CCA', null], every: 30 };
const row = (rows: LogRow[], id: string) => rows.find((r) => r.id === id)!;
const noG = (r: LogRow) => Object.assign(r, { g: null, word: null, gReason: 'notRecorded' });
export const three = () => logbookOf([TWIN, PROP, JET], (rows) => {
  // A firm and a hard one, two without a G, one without any landing, one without a block time and one that was not judged.
  Object.assign(row(rows, 't0f7'), { g: 1.62, word: 'firm', rate: 402 });
  Object.assign(row(rows, 't2f1'), { g: 1.81, word: 'hard', rate: 505 });
  noG(row(rows, 't0f3'));
  Object.assign(noG(row(rows, 't0f12')), { rate: null });
  Object.assign(row(rows, 't0f20'), { blockMinutes: null, stable1000: null });
  Object.assign(row(rows, 't0f5'), { stable1000: null });
});
const withoutG = () => logbookOf([{ ...TWIN, many: 12 }, { ...PROP, many: 6 }], (rows) => rows.forEach(noG));
const known = () => logbookOf([{ ...TWIN, type: 'B738', many: 14 }, { ...PROP, type: 'AT76' }, { ...JET, type: 'B77W' }, { ...JET, type: null, many: 3, frames: [null] }]);

/** `code`: the type whose page is open; without one it is the tab. */
export interface AircraftView { insights: Insights; code?: string }
export const aircraftViews = {
  full: () => ({ insights: three() }),
  'types with a drawing': () => ({ insights: known() }),
  'without a G': () => ({ insights: withoutG() }),
  one: () => ({ insights: loadInsights('one') }),
  none: () => ({ insights: loadInsights('none') }),
  type: () => ({ insights: three(), code: 'XTWN' }),
  'type with a general limit': () => ({ insights: three(), code: 'XTRI' }),
  'type without a G': () => ({ insights: withoutG(), code: 'XTWN' }),
  'type flown four times': () => ({ insights: loadInsights('four'), code: 'XTWN' }),
  'type not told': () => ({ insights: known(), code: '' }),
} satisfies Record<string, () => AircraftView>;

/** The Logbook on the tab, or on the page of the type. */
export async function openAircraft({ insights, code }: AircraftView, options = {}) {
  const line = await openLogbook({ told: load('vatsim-cruise'), insights, history: historyAt() }, 'Aircraft', options), { page } = line;
  // A drawing is a file of its own.
  const drawn = async () => { for (const end = Date.now() + 20_000; Date.now() < end && page.all('.wl-page-insights-aircraft__plane:empty').length;) await settle(); };
  await drawn();
  if (code !== undefined) { const row = page.all('[data-press="ac.open"]')[insights.types.findIndex((t) => t.key === code)] as HTMLElement; row.focus(); page.click(row); for (const end = Date.now() + 20_000; Date.now() < end && !page.all('#one-type').length;) await settle(); await drawn(); }
  return line;
}
