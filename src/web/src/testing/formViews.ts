// What the form is drawn from in its tests, its scene and the check of the maps: the invented flights of the home page, with the core's medians
// as each view needs them.
import type { Figure, FormRow, Insights } from '../state.ts';
import { latest } from './homeViews.ts';
import { loadInsights } from './snapshots.ts';

const of = (value: number | null, counted = 10): Figure => ({ value, counted: value === null ? 0 : counted, of: 10 });
const row = (value: number | null, first10: number | null, counted = 10): FormRow => ({ last10: of(value, counted), first10, told: 20 });

function flown(change: (view: Insights) => void = () => {}): Insights {
  const view = latest(), { form } = view.home;
  view.home.form = { ...form, approach: row(8, 6, 9), touchdown: row(1.27, 1.36), descent: row(1.6, 6.2), airTime: row(2.1, 2.9), pushback: row(24, 31) };
  view.you.rate = { ...view.you.rate, last10: of(185), first10: 240 };
  change(view);
  return view;
}
/** With so few flights the core gives no first ten. */
export function few(flights: 1 | 4 | 19): Insights {
  if (flights !== 19) return loadInsights(flights === 1 ? 'one' : 'four');
  return flown((view) => {
    view.flights = 19;
    view.logbook = view.logbook.slice(0, 19);
    const { form } = view.home;
    for (const one of [form.approach, form.touchdown, form.descent, form.airTime, form.pushback]) Object.assign(one, { first10: null, told: 19 });
    view.you.rate.first10 = null;
  });
}
export const formViews = {
  full: () => flown(),
  'under twenty': () => few(4),
  'less good': () => flown((view) => {
    const { form } = view.home;
    Object.assign(form, { approach: row(5, 8), touchdown: row(1.62, 1.31), descent: row(7, 2), airTime: row(3.1, 2.9), pushback: row(66, 40) });
    view.you.rate = { ...view.you.rate, last10: of(410), first10: 210 };
  }),
  'not recorded': () => flown((view) => {
    const { form } = view.home;
    Object.assign(form, { approach: row(null, null), touchdown: row(null, null), descent: row(null, null), airTime: row(null, null), pushback: row(null, null) });
    view.home.latest = null;
  }),
  'no rate': () => flown((view) => {
    Object.assign(view.home.form, { touchdown: row(1.5, 1.46, 7) });
    view.you.rate = { ...view.you.rate, last10: of(null), first10: null };
  }),
} satisfies Record<string, () => Insights>;
