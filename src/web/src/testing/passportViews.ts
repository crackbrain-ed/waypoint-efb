// What the passport and the rhythm are drawn from in their tests, their scene and the check of the maps: the invented flights of the home page,
// with the airports and the days each view needs.
import type { AirportStats, Insights } from '../state.ts';
import { latest } from './homeViews.ts';
import { loadInsights } from './snapshots.ts';

const none = { value: null, counted: 0, of: 0 };
export const airport = (code: string, visits: number, more: Partial<AirportStats> = {}): AirportStats => ({
  code, visits, flights: visits * 2, firstVisit: visits ? '2025-12-27' : null, rate: none, stable: { stable: 0, judged: 0, cantTell: 0 } as AirportStats['stable'], taxiIn: none, taxiOut: none, log: [], imported: 0, g: none, ...more,
});
/** Flights on these days, the newest last. */
export const daysOf = (days: string[]) => [...new Set(days)].sort().map((date) => ({ date, flights: days.filter((d) => d === date).length, imported: 0 }));
/** A day with only an imported session. */
export const imported = (date: string) => ({ date, flights: 0, imported: 1 });
export const FRIDAYS = ['2025-11-14', '2025-11-21', '2025-11-28', '2025-12-05', '2025-12-19', '2025-12-26', '2026-01-09'];

function flown(change: (view: Insights) => void): Insights {
  const view = latest();
  view.airports = { ...view.airports, home: 'XEXA', airports: [airport('XEXA', 12, { firstVisit: '2025-05-22' }), airport('XEXB', 5, { firstVisit: '2026-01-03' }), airport('XEXC', 1, { firstVisit: '2025-12-27' })] };
  change(view);
  return view;
}
export const passportViews = {
  full: () => flown((view) => { view.you.calendar.days = daysOf([...FRIDAYS, '2025-11-05', '2025-11-22', '2025-11-29', '2025-12-23', '2026-01-10', '2026-01-10']); }),
  // XEXD is in no directory.
  'a country not known': () => flown((view) => { view.airports.airports.push(airport('XEXD', 1, { firstVisit: '2025-11-23' })); }),
  'the first flight': () => loadInsights('one'),
  'no landing yet': () => {
    const view = loadInsights('one');
    view.airports = { ...view.airports, home: 'XEXA', airports: [airport('XEXA', 0, { flights: 1 }), airport('XEXB', 0, { imported: 3 })] };
    return view;
  },
} satisfies Record<string, () => Insights>;
