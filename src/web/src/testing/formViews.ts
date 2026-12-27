// What the form, the focus and what is next are drawn from in their tests, their scene and the check of the maps: the invented flights of the
// home page, with the core's medians and goals as each view needs them.
import type { Coaching, Figure, FormRow, GoalId, GoalView, Insights } from '../state.ts';
import { latest } from './homeViews.ts';
import { loadInsights } from './snapshots.ts';

const of = (value: number | null, counted = 10): Figure => ({ value, counted: value === null ? 0 : counted, of: 10 });
const row = (value: number | null, first10: number | null, counted = 10): FormRow => ({ last10: of(value, counted), first10, told: 20 });
export const goal = (id: GoalId, last: boolean[], more: Partial<GoalView> = {}): GoalView => ({ id, chosen: true, type: null, from: null, to: null, last, met: last.filter(Boolean).length, unjudged: 0, try: null, flights: [], misses: null, since: null, ...more });
const met = [true, true, true, true, true];

function flown(change: (view: Insights) => void = () => {}, goals: GoalView[] = [goal('stable', met, { chosen: false })], coaching: Partial<Coaching> = {}): Insights {
  const view = latest(), { form } = view.home;
  view.home.form = { ...form, approach: row(8, 6, 9), touchdown: row(1.27, 1.36), descent: row(1.6, 6.2), airTime: row(2.1, 2.9), pushback: row(24, 31) };
  view.you.rate = { ...view.you.rate, last10: of(185), first10: 240 };
  view.you.next = { hours: 100, toGo: 8, streak: { landings: 20, toGo: 4 } };
  view.coaching = { ...view.coaching, version: 'v1', open: true, goals, ...coaching };
  change(view);
  return view;
}
/** With so few flights the core gives no first ten and no goal. */
export function few(flights: 1 | 4 | 19): Insights {
  if (flights !== 19) return loadInsights(flights === 1 ? 'one' : 'four');
  return flown((view) => {
    view.flights = 19;
    view.logbook = view.logbook.slice(0, 19);
    const { form } = view.home;
    for (const one of [form.approach, form.touchdown, form.descent, form.airTime, form.pushback]) Object.assign(one, { first10: null, told: 19 });
    view.you.rate.first10 = null;
  }, [], { open: false });
}
export const slower: GoalView['try'] = { kind: 'try', topic: 'slowEarlier', values: {}, history: null, count: null, ofLast: null };
export const formViews = {
  full: () => flown(),
  'under twenty': () => few(4),
  'less good': () => flown((view) => {
    const { form } = view.home;
    Object.assign(form, { approach: row(5, 8), touchdown: row(1.62, 1.31), descent: row(7, 2), airTime: row(3.1, 2.9), pushback: row(66, 40) });
    view.you.rate = { ...view.you.rate, last10: of(410), first10: 210 };
  }, [goal('rate', [false, true, false, true, true], { from: 100, to: 250, unjudged: 1 }), goal('stable', [false, false, false, false, false], { unjudged: 3, try: slower })]),
  'not recorded': () => flown((view) => {
    const { form } = view.home;
    Object.assign(form, { approach: row(null, null), touchdown: row(null, null), descent: row(null, null), airTime: row(null, null), pushback: row(null, null) });
    view.home.latest = null;
  }, [goal('descent', [], { unjudged: 5 }), goal('pushback', [])]),
  'no goal': () => flown((view) => {
    Object.assign(view.home.form, { touchdown: row(1.5, 1.46, 7) });
    view.you.rate = { ...view.you.rate, last10: of(null), first10: null };
  }, []),
} satisfies Record<string, () => Insights>;
/** The goals of another window, which a refusal shows. */
export const newer = (view: Insights): Coaching => ({ ...view.coaching, version: 'v2', goals: [goal('descent', met), goal('pushback', met)] });
/** What the core says to goals that were changed in another window meanwhile. */
export const REFUSED = 'Your goals have changed since this page showed them. Nothing was saved: check them and try again.';
/** The sheet as a pilot brings it there. */
export const sheets: Record<string, { view: () => Insights; first?: 'rate'; band?: string; stale?: true }> = {
  sheet: { view: formViews.full }, 'sheet with a band': { view: formViews['less good'], band: '150-300' }, 'sheet refused': { view: formViews.full, first: 'rate', stale: true },
};
