// What the passport and the rhythm are drawn from in their tests, their scene and the check of the maps: the invented flights of the home page,
// with the airports and the days each view needs.
import type { AirportStats, Insights } from '../state.ts';
import { daysOf, latest } from './homeViews.ts';
import { loadInsights } from './snapshots.ts';

const none = { value: null, counted: 0, of: 0 };
export const airport = (code: string, visits: number, more: Partial<AirportStats> = {}): AirportStats => ({
  code, visits, flights: visits * 2, firstVisit: visits ? '2025-12-27' : null, rate: none, stable: { stable: 0, judged: 0, cantTell: 0 } as AirportStats['stable'], taxiIn: none, taxiOut: none, log: [], imported: 0, g: none, ...more,
});
/** A day with only an imported session. */
export const imported = (date: string) => ({ date, flights: 0, imported: 1 });
export const FRIDAYS = ['2025-11-14', '2025-11-21', '2025-11-28', '2025-12-05', '2025-12-19', '2025-12-26', '2026-01-09'];

function flown(change: (view: Insights) => void): Insights {
  const view = latest();
  view.airports = { ...view.airports, home: 'XEXA', airports: [airport('XEXA', 12, { firstVisit: '2025-05-22' }), airport('XEXB', 5, { firstVisit: '2026-01-03' }), airport('XEXC', 1, { firstVisit: '2025-12-27' })] };
  change(view);
  return view;
}
/** Fridays before the ten weeks: with them the logbook has its twenty flights. */
const EARLIER = ['2025-09-05', '2025-09-12', '2025-09-19', '2025-09-26', '2025-10-03', '2025-10-10', '2025-10-17'];
export const passportViews = {
  full: () => flown((view) => {
    const days = [...FRIDAYS, ...['2025-11-05', '2025-11-22', '2025-11-29', '2025-12-23', '2026-01-10', '2026-01-10'], ...EARLIER].sort().reverse();
    view.logbook = view.logbook.map((row, i) => ({ ...row, date: days[i] }));
    view.types = view.types.map((t) => ({ ...t, lastFlown: days[0] }));
    view.you.calendar.days = daysOf(view.logbook.map((r) => r.date));
  }),
  // XEXD is in no directory.
  'a country not known': () => flown((view) => { view.airports.airports.push(airport('XEXD', 1, { firstVisit: '2025-11-23' })); }),
  'the first flight': () => loadInsights('one'),
  'no landing yet': () => {
    const view = loadInsights('one');
    view.airports = { ...view.airports, home: 'XEXA', airports: [airport('XEXA', 0, { flights: 1 }), airport('XEXB', 0, { imported: 3 })] };
    return view;
  },
} satisfies Record<string, () => Insights>;
