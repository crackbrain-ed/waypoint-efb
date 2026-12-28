// What the part "For the next flight" and the page of the goals are drawn from in their tests, their scene and the check of the maps.
import type { Coaching, GoalView, Insights } from '../state.ts';
import { closed, coached, counted, goal, measured, named, since } from './goals.ts';
import { latest } from './homeViews.ts';

const book = () => measured(latest(), true);
const having = (goals: (view: Insights) => GoalView[], more: Partial<Coaching> = {}) => { const view = book(); return coached(view, goals(view), more); };
/** The core's sentence of what goes with a start of descent that was late (Insights/Together.cs). */
export const GOES = 'Started down more than 2 min late: stable at 1,000 ft on 26 of 63 flights. All others: on 104 of 116. Counted over 2 of your 3 types.';
/** What the core says since a goal was picked (FocusGoals.Say), with enough flights on both sides and with too few. */
export const SINCE = 'Missed on 5 of 9 flights since you picked it. Before: on 7 of 11 flights. Counted on the XTWN alone. Two counts, not a change. A goal is often picked after a weak stretch, and then part of a difference comes by itself.';
export const FEW_SINCE = 'Missed on 2 of 3 flights since you picked it. Before: on 6 of 17 flights. Counted on the XTWN alone. Too few to call it a change.';
const goesWith = (view: Insights): Insights => ({
  ...view, answers: { ...view.answers, goesWith: { pair: { first: { id: 'late', count: 63, met: 26, middle: null }, second: { id: 'notLate', count: 116, met: 104, middle: null }, waits: false, difference: null, enough: true, sets: { 'first.count': 'type=XTWN;down=late', 'first.met': 'type=XTWN;down=late;app=stable', 'second.count': 'type=XTWN;down=notlate', 'second.met': 'type=XTWN;down=notlate;app=stable' } }, types: 2, ofTypes: 3, words: GOES } },
});
const PLACE: GoalView['try'] = { kind: 'place', topic: 'touchdownPlace', values: { point: 2100, before: 0, exact: 0 }, history: null, count: null, ofLast: null };

export const focusViews = {
  /** As the design draws it: wayPoint names one thing. */
  named: () => having((v) => [named(v)]),
  goal: () => goesWith(having((v) => [counted(v, { id: 'descent' }, { since: since([5, 9], [7, 11], SINCE) })])),
  'two goals': () => having((v) => [counted(v, { id: 'stable' }, { since: since([2, 3], [6, 17], FEW_SINCE) }), counted(v, { id: 'pushback' })]),
  touchdown: () => having((v) => [counted(v, { id: 'touchdown' }, { try: PLACE }), counted(v, { id: 'rate', from: 150, to: 250 })]),
  runway: () => having((v) => [counted(v, { id: 'threshold' }), counted(v, { id: 'centreline' })]),
  'not judged': () => { const view = book(); view.logbook = view.logbook.map((r) => ({ ...r, measures: r.measures.map(() => null) })); return coached(view, [counted(view, { id: 'descent' })]); },
  'being counted': () => ({ ...having(() => [goal('threshold', [], { waits: true })]), waiting: 12 }),
  waiting: () => ({ ...having(() => [], { waiting: 12 }), waiting: 12 }),
  'nothing missed': () => having(() => []),
  'too few': () => { const view = closed(book()); return { ...view, flights: 7, unreadable: 0, logbook: view.logbook.slice(0, 7), types: view.types.map((t) => ({ ...t, flights: 7 })) }; },
} satisfies Record<string, () => Insights>;

/** The goals of another window, which a refusal shows. */
export const newer = (view: Insights): Coaching => ({ ...view.coaching, version: 'v2', goals: [goal('descent', [true]), goal('pushback', [true])] });
/** What the core says to goals that were changed in another window meanwhile. */
export const REFUSED = 'Your goals have changed since this page showed them. Nothing was saved: check them and try again.';
/** The page of the goals as a pilot brings it there. */
export const goalViews: Record<string, { view: () => Insights; first?: 'rate'; stale?: true }> = {
  page: { view: focusViews.named },
  'page with a band': { view: focusViews.touchdown },
  'page refused': { view: focusViews.named, first: 'rate', stale: true },
  'page waiting': { view: () => { const view = focusViews['being counted'](); view.coaching.missed = view.coaching.missed.map((m) => (m.id === 'threshold' || m.id === 'centreline' ? { ...m, misses: null } : m)); return view; } },
};
