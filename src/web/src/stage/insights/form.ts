// Your form: the first ten flights against the last ten, a row for each habit. The figures are the core's medians and
// the words are today's (insightsHome.ts). The touchdown has a page of its own (landing.ts) and no row here.
import { formLines, type FormLine } from '../../insightsHome.ts';
import type { Insights } from '../../state.ts';

export interface FormRow {
  id: string; name: string;
  word?: string;
  /** No praise: as usual, less good lately, or outside the aim. */
  quiet?: boolean;
  first?: number;
  /** Null: not recorded, or nothing that has a tape. */
  last: number | null;
  aim: { from: number; to: number };
  scale: { from: number; to: number };
  said: string;
  /** The sentence under the tape, around its figure. */
  before: string; value: string; after: string;
}
export interface FormSigns { kind: 'before' | 'newest' | 'band'; text: string }
export interface Form { signs: FormSigns[]; rows: FormRow[] }

export const words = { title: 'Your form', none: 'Not recorded' };
const SHARE = { from: 0, to: 100 };
const wasOf = (was: string | null) => (was ? `, was ${was}` : '');

function rowOf({ id, name, before, value, after, was, tape, word, label }: FormLine): FormRow {
  const base = { id, name, scale: SHARE, aim: { from: tape?.zoneFrom ?? 0, to: tape?.zoneTo ?? 0 }, said: label };
  if (!tape) return { ...base, last: null, before: words.none, value: '', after: '' };
  return {
    ...base, last: tape.now, ...(tape.then !== null && { first: tape.then }), ...(word && { word: word.text, ...((word.quiet || word.icon === 'minus') && { quiet: true }) }),
    before, value, after: `${after && ` ${after}`}${wasOf(was)}`,
  };
}

export function formOf(view: Insights): Form {
  const rows = formLines(view).map(rowOf);
  return {
    signs: [
      ...(rows.some((r) => r.first !== undefined) ? [{ kind: 'before' as const, text: 'first 10 flights' }] : []),
      { kind: 'newest', text: view.flights === 1 ? 'your flight' : `last ${Math.min(view.flights, 10)}` }, { kind: 'band', text: 'your aim' },
    ],
    rows,
  };
}
