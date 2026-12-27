// What was asked for at a question beside its id, and its flights in groups, as `GET /api/insights/answer/{id}?type=&range=&split=` has them: invented counts.
import type { Asked, AnswerRange, Insights, QuestionId, SplitBy, SplitGroup } from '../state.ts';

const SPLITS: SplitBy[] = ['wind', 'to', 'down', 'len', 'eve', 'reg', 'app'];
const middleOf = (v: number[]) => { const s = [...v].sort((a, b) => a - b); return (s[(s.length - 1) >> 1] + s[s.length >> 1]) / 2; };
/** `values` of flights that can be told; of the stable ones how many were. */
export function group(id: string | null, count: number, values: number[], { type, by, range, toGo = 0, stable = false }: { type: string; by: SplitBy; range: AnswerRange; toGo?: number; stable?: boolean }): SplitGroup {
  const told = values.length >= 8 && !toGo, value = !told ? null : stable ? values.filter(Boolean).length : +middleOf(values).toFixed(2);
  return { id, count, middle: { value, count: values.length, of: count, toGo }, values, sets: id === null || !count ? null : { count: `type=${type}${range === 'all' ? '' : `;last=${range}`};${by}=${id}` } };
}
export function askedOf(id: QuestionId, type: string, flights: number, range: AnswerRange, by: SplitBy, groups: SplitGroup[] | null, more: Partial<Asked> = {}, left: { cantTell?: number; toCome?: number } = {}): Asked {
  const ranges = (['20', '50', 'all'] as const).filter((r) => r === '20' || (r === '50' ? flights > 50 : flights > 20)), without: Partial<Record<QuestionId, SplitBy[]>> = { stable: ['app'], descent: ['app', 'down'], plan: SPLITS };
  return { type, range, flights, ranges, splits: groups ? SPLITS.filter((s) => !without[id]?.includes(s)) : [], split: { by, groups, cantTell: left.cantTell ?? 0, toCome: left.toCome ?? 0 }, ...more };
}
/** `n` values that jump about between two ends, the same in each run. */
export const jumping = (n: number, from: number, to: number) => Array.from({ length: n }, (_, i) => +(from + (((i * 7 + 3) % n) / Math.max(1, n - 1)) * (to - from)).toFixed(2));
export const yes = (n: number, of: number) => Array.from({ length: of }, (_, i) => Number(i < n));

/** A second type in a book, older than the first: the choice of a type is there. */
export function twoTypes(view: Insights): Insights {
  const back = view.logbook.length - 9;
  return { ...view, types: [...view.types, { ...view.types[0], key: 'XPRP', name: 'Example Turboprop', flights: 9 }], logbook: view.logbook.map((r, i) => (i >= back ? { ...r, aircraft: 'XPRP' } : r)) };
}
