// The page "How much of the way had ATC online?" for its tests, its scene and the check of the maps: invented flights and positions.
import type { AnswerPageOf, AtcOn, AtcStretch, Insights, PositionOn } from '../state.ts';
import { answer, answerOf, withOne } from './answerViews.ts';
import { latest, three } from './homeViews.ts';

export interface AtcCase { insights: Insights; given: AnswerPageOf<'atc'> }
type Part = [state: AtcStretch['state'], minutes: number];
const OFF = Date.parse('2026-01-09T18:46:00Z'), at = (minutes: number) => new Date(OFF + minutes * 60_000).toISOString();
/** Of the flight `n` before the newest one of the view. */
export function along({ logbook }: Insights, n: number, parts: readonly Part[]): AtcOn {
  const { id, date, from, to, landedAt } = logbook[n]; let done = 0;
  return { id, date, from, to: to ?? landedAt, along: parts.map(([state, minutes]) => ({ state, from: at(done), to: at(done += minutes) })) };
}
const position = (kind: PositionOn['kind'], callsign: string | null, name: string | null, from: number, to: number): PositionOn => ({ kind, callsign, name, from: at(from), to: at(to) });
export const POSITIONS = [
  position('tower', 'XEXB_TWR', 'XEXB Tower', -1, 2), position('approach', 'XEXB_APP', 'XEXB Approach', 2, 5), position('centre', 'XEXX_CTR', 'Example Control', 5, 27),
  position('approach', 'XEXA_APP', 'XEXA Approach', 64, 92), position('tower', 'XEXA_TWR', null, 92, 101),
];
export const caseOf = (insights: Insights, flights: AtcOn[], positions: PositionOn[]): AtcCase => {
  const long = (...states: AtcStretch['state'][]) => flights.flatMap((f) => f.along).filter((a) => states.includes(a.state)).reduce((n, a) => n + Date.parse(a.to) - Date.parse(a.from), 0), of100 = Math.round((100 * long('online')) / (long('online', 'noneSeen') || 1));
  const view = withOne(insights, answer('atc', { flight: flights.at(-1)!.id, count: flights.length, of: insights.flights, values: { of100 } }));
  return { insights: view, given: { ...answerOf(view, 'atc'), page: { flights, positions } } as AnswerPageOf<'atc'> };
};
const NEWEST: Part[] = [['online', 27], ['noneSeen', 37], ['online', 37]];
const BEFORE: Part[][] = [
  [['online', 21], ['noneSeen', 60], ['online', 22]], [['online', 74], ['noneSeen', 31]], [['online', 12], ['noneSeen', 71], ['unknown', 20]], [['noneSeen', 101]], [['online', 30], ['noneSeen', 24], ['online', 50]],
  [['unknown', 9], ['online', 28], ['noneSeen', 44], ['online', 23]], [['online', 44], ['noneSeen', 61]], [['online', 104]], [['noneSeen', 80], ['online', 24]], [['online', 33], ['noneSeen', 30], ['online', 41]], [['unknown', 100], ['online', 0.4]],
];
const twelve = (view: Insights, newest: Part[]) => [newest, ...BEFORE].map((parts, n) => along(view, n, parts)).reverse();

export const atcCases = {
  atc: () => { const view = latest(); return caseOf(view, twelve(view, NEWEST), POSITIONS); },
  'atc one': () => { const view = three(); return caseOf(view, [along(view, 0, NEWEST)], POSITIONS.slice(0, 3)); },
  // The last flight kept nothing: the newest here is the one before it.
  'atc none seen': () => { const view = latest(); return caseOf(view, [along(view, 2, BEFORE[1]), along(view, 1, [['noneSeen', 104]])], []); },
} satisfies Record<string, () => AtcCase>;
