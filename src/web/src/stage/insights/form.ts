// Your form: the first ten flights against the last ten, a row for each habit but those that stand on the page of their question. The figures are the core's medians and
// the words are today's (insightsHome.ts).
import { formLines, type FormLine } from '../../insightsHome.ts';
import type { FormRow as Tens, Insights } from '../../state.ts';
import { formatNumber } from '../../wire/format.ts';
import { CHANGED_FROM } from './answers/words.ts';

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
  /** It is the plan's and was not flown. */
  tag?: string;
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

/** What was burned is not measured: the plan's figure, and it says so. */
function fuelOf(view: Insights): FormRow {
  const burn = view.home.latest?.plan?.fuel.burnKg ?? null, base = { id: 'fuel', name: 'Fuel', last: null, scale: SHARE, aim: { from: 0, to: 0 }, said: '' };
  return burn === null ? { ...base, before: words.none, value: '', after: '' } : { ...base, before: 'Trip fuel, last flight', value: `${formatNumber(burn)} kg`, after: '', tag: 'plan' };
}

/** These have the page of their question. */
const ELSEWHERE = ['approach', 'descent'];
/** One habit on the page of its question, from the flights with its type: the last ten against the aim, and the first ten beside them once there are 60. Null while the core gives no last ten. */
export function habitOf(view: Insights, id: 'approach' | 'descent', form: Tens): { title: string; signs: FormSigns[]; row: FormRow } | null {
  const { last10: { value, counted }, told } = form, ten = told >= CHANGED_FROM && form.first10 !== null;
  if (value === null) return null;
  const line = formLines({ ...view, home: { ...view.home, form: { ...view.home.form, [id]: { ...form, first10: ten ? form.first10 : null } } } }).find((l) => l.id === id)!;
  const { word: _, quiet: __, ...row } = rowOf(line), { last, aim } = row;
  return {
    title: ten ? 'First 10 and last 10 flights' : `Last ${counted} flights`, signs: signsOf([row], counted),
    row: { ...row, ...(last !== null && last >= aim.from && last <= aim.to && { word: 'In your aim' }) },
  };
}

const signsOf = (rows: readonly FormRow[], count: number): FormSigns[] => [
  ...(rows.some((r) => r.first !== undefined) ? [{ kind: 'before' as const, text: 'first 10 flights' }] : []),
  { kind: 'newest', text: count === 1 ? 'your flight' : `last ${count}` }, { kind: 'band', text: 'your aim' },
];

export function formOf(view: Insights): Form {
  const rows = [...formLines(view).filter((line) => !ELSEWHERE.includes(line.id)).map(rowOf), fuelOf(view)];
  return { signs: signsOf(rows, Math.min(view.flights, 10)), rows };
}
