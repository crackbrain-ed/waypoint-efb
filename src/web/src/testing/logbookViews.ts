// What the new Logbook is drawn from in its tests, its scenes and the check of the maps: invented flights, and the history in each of its states.
import type { HistoryPreview, HistoryState, Insights, LogRow, MeasureId, Snapshot } from '../state.ts';
import type { Minutes, Pressed } from './momentViews.ts';
import { load, loadInsights } from './snapshots.ts';

export const historyAt = (more: Partial<HistoryState> = {}): HistoryState => ({ hasId: true, state: 'idle', read: null, total: null, problem: null, preview: null, kept: null, added: null, ...more });
export const previewOf = (more: Partial<HistoryPreview> = {}): HistoryPreview => ({
  stamp: 's1', readAt: '2026-01-10T09:00:00+00:00', sessions: 214, new: 214, onlineMinutes: 23_460, first: '2021-03-04T18:00:00+00:00', last: '2026-01-08T20:00:00+00:00', withRoute: 41, gainRoute: 0, pilotHours: 402.4,
  filingsTold: true, controllers: 6, unfinished: 1, unreadable: 0, rows: 214, total: 214, incomplete: null, ...more,
});

/** The airports the core knows, one of them with a long name. XEXD is not among them. */
export const airports = [
  { icao: 'XEXA', city: 'Exampleton', name: null }, { icao: 'XEXB', city: 'Sampleville', name: 'Sampleville International' },
  { icao: 'XEXC', city: 'Testford upon Example', name: 'Northern Example Regional and Intercontinental Airport' },
].map((a) => ({ iata: null, country: 'Exampleland', ...a }));

const G = [1.24, 1.29, 1.42, 1.22, 1.23, 1.57, 1.33, 1.24, null, 1.3, 1.31, 1.27, 1.19, 1.38, 1.17, 1.21, 1.56, 1.22, null, 1.28], RATE = [150, 185, 260, 140, 150, 390, 210, 160, null, 190, 200, 170, 120, 240, 130, 140, 410, 150, 220, 180];
const DAYS = ['2026-01-10', '2026-01-02', '2025-12-27', '2025-12-20', '2025-12-19', '2025-12-14', '2025-12-13', '2025-12-07', '2025-12-06', '2025-11-29', '2025-11-23', '2025-11-21', '2025-11-15', '2025-11-09', '2025-11-08', '2025-11-02', '2025-11-01', '2025-10-25', '2025-10-20', '2025-10-18'];
const word = (g: number) => (g < 1.2 ? 'soft' : g <= 1.5 ? 'good' : 'firm') as LogRow['word'];
/** Twenty flights with landings of every kind, one without a G and one without any. */
export function twenty(more: Partial<Insights> = {}): Insights {
  const view = loadInsights('full-imported'), row = view.logbook[0];
  const logbook = DAYS.map((date, i): LogRow => ({
    ...row, id: `f${i}`, date, from: i % 2 ? 'XEXA' : 'XEXB', to: i % 2 ? 'XEXB' : 'XEXA', aircraft: 'XTWN', registration: 'XX-AAA', callsign: 'XAMPLE1', blockMinutes: 52 + i, g: G[i], word: G[i] === null ? null : word(G[i]!), rate: RATE[i],
    gReason: G[i] === null ? 'notRecorded' : null, landing: RATE[i] === null ? { state: 'none', number: null } : i === 3 ? { state: 'partsOnly', number: null } : { state: 'scored', number: 92 - i }, ...(i === 2 && { aircraft: null, registration: null, blockMinutes: null }), ...(i === 4 && { to: null, toReason: 'noAirport' }), ...(i === 1 && { to: 'XEXC' }), ...(i === 3 && { from: 'XEXD' }),
  }));
  const types = view.types.slice(0, 1).map((t) => ({ ...t, key: 'XTWN', name: 'XTWN' }));
  return { ...view, now: '2026-01-10T09:50:00+00:00', today: '2026-01-10', flights: 20, unreadable: 1, logbook, types, home: { ...view.home, run: { now: 5, longest: 16 } }, ...more };
}

/** The same with what stood out on each: a measure, nothing, too few flights before it, and one still being worked out; and a diverted one. */
export function told20(more: Partial<Insights> = {}): Insights {
  const view = twenty(more), at = (id: MeasureId, value: number) => view.measures.map((m) => (m === id ? value : null));
  const out: Record<number, Partial<LogRow>> = {
    0: { stoodOut: 'descent', measures: at('descent', 6) }, 2: { stoodOut: 'waits', runwayToCome: true }, 3: { stoodOut: 'speed', measures: at('speed', 26) }, 5: { stoodOut: 'touchdown', measures: at('touchdown', 1.57), to: null, toReason: 'endedElsewhere', landedAt: 'XEXC', plannedTo: 'XEXB' },
    6: { stoodOut: 'pushback', measures: at('pushback', 52) }, 7: { stoodOut: 'point', measures: at('point', 3100), exact: false }, 9: { stoodOut: 'airTime', measures: at('airTime', -7) }, 10: { stoodOut: 'tooFew', atStand: 7 }, 11: { stoodOut: 'tooFew', atStand: null },
  };
  view.logbook = view.logbook.map((r, i) => ({ ...r, stoodOut: 'nothing', measures: view.measures.map(() => null), atStand: null, plannedTo: null, runwayToCome: false, ...out[i] }));
  return view;
}

export interface LogbookView { told: Snapshot; insights: Insights | 'reading' | { refused: string }; history: HistoryState; asks?: boolean; /** Of the last flight. */ minutes?: Minutes; page?: { refused: string }; pressed?: Pressed }
const told = () => load('vatsim-cruise');
export const logbookViews = {
  flights: () => ({ told: told(), insights: told20(), history: historyAt() }),
  list: () => ({ told: told(), insights: told20(), history: historyAt() }),
  foot: () => ({ told: told(), insights: told20(), history: historyAt() }),
  asking: () => ({ told: told(), insights: told20(), history: historyAt(), asks: true }),
  preview: () => ({ told: told(), insights: told20({ imported: null, unreadable: 0 }), history: historyAt({ state: 'preview', preview: previewOf() }) }),
  network: () => ({ told: told(), insights: told20({ imported: null, unreadable: 0 }), history: historyAt({ state: 'reading', read: 120, total: 300 }) }),
  none: () => ({ told: told(), insights: loadInsights('none'), history: historyAt() }),
  imported: () => ({ told: told(), insights: loadInsights('imported'), history: historyAt() }),
  waiting: () => ({ told: told(), insights: told20({ waiting: 214 }), history: historyAt() }),
  reading: () => ({ told: told(), insights: 'reading' as const, history: historyAt() }),
  unread: () => ({ told: told(), insights: { refused: "wayPoint can't read your flights file." }, history: historyAt() }),
} satisfies Record<string, () => LogbookView>;
/** Views that begin at the lower end of the page. */
export const atFoot = ['foot', 'asking', 'preview', 'network'];
