// What the last 20 flights are drawn from in their tests, their scene and the check of the maps: the invented flights of the home page, with fewer of them, or with less recorded.
import type { Insights, LogRow } from '../state.ts';
import { latest } from './homeViews.ts';

const rows = (view: Insights) => view.logbook;
const flown = (many: number, change: (rows: LogRow[], view: Insights) => void = () => {}): Insights => {
  const view = latest();
  view.logbook = view.logbook.slice(0, many);
  view.flights = many;
  // Not every approach was stable, or recorded.
  for (const [i, high, low] of [[5, false, false], [9, null, null], [12, false, true], [16, false, false]] as const) if (rows(view)[i]) Object.assign(rows(view)[i], { stable1000: high, stable500: low });
  if (rows(view)[2]) rows(view)[2].aircraft = 'XTWN';
  if (many < 3) view.home.run = null;
  change(view.logbook, view);
  return view;
};
const noG = (row: LogRow, rate: number | null) => Object.assign(row, { g: null, word: null, gReason: 'notRecorded', rate });
export const last20Views = {
  full: () => flown(20),
  seven: () => flown(7),
  three: () => flown(3),
  one: () => flown(1),
  'a hard one': () => flown(20, (rows) => { Object.assign(rows[2], { g: 2.31, word: 'hard', rate: 610 }); }),
  'two types': () => flown(20, (rows, view) => {
    // The same G is hard on the one and firm on the other.
    view.types.push({ ...view.types[0], key: 'XJET', name: 'XJET', limit: { ...view.types[0].limit, g: 1.75, general: true, quality: 'general' } });
    Object.assign(view.types[0].limit, { g: 2.6, general: false });
    Object.assign(rows[1], { aircraft: 'XJET', g: 1.8, word: 'hard', rate: 520 });
    Object.assign(rows[4], { aircraft: 'XTWN', g: 1.8, word: 'firm', rate: 500 });
  }),
  'without a G': () => flown(20, (rows) => { noG(rows[0], 220); noG(rows[3], 640); noG(rows[13], 180); }),
  'not recorded': () => flown(20, (rows) => {
    noG(rows[0], null);
    Object.assign(rows[0], { stable1000: null, stable500: null, landing: { state: 'none', number: null } });
    ([[true, true], [true, false], [true, null], [false, true], [false, false], [false, null], [null, true], [null, false]] as const).forEach(([high, low], i) => { Object.assign(rows[i + 1], { stable1000: high, stable500: low }); });
    rows[1].rate = null;
  }),
} satisfies Record<string, () => Insights>;
/** Those with more than one flight: under two there is no chart, and the list says it all. */
export const landed = Object.keys(last20Views).filter((name) => name !== 'one') as (keyof typeof last20Views)[];
