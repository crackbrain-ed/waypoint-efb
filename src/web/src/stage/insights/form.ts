// Your form: the first ten flights against the last ten, a row for each habit, and what comes next. The figures are the core's medians and
// the words are today's (insightsHome.ts). The landing stands in G with its rate beside it; its aim is the core's too.
import { untold } from '../../insights.ts';
import { formLines, type FormLine } from '../../insightsHome.ts';
import type { Insights } from '../../state.ts';
import { formatNumber } from '../../wire/format.ts';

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
export interface Next { id: string; name: string; left: string; share: number }

export const words = { title: 'Your form', next: 'Next up', none: 'Not recorded' };
const SHARE = { from: 0, to: 100 }, G_SCALE = { from: 1, to: 2 };
const wasOf = (was: string | null) => (was ? `, was ${was}` : '');

function rowOf({ id, name, before, value, after, was, tape, word, label }: FormLine): FormRow {
  const base = { id, name, scale: SHARE, aim: { from: tape?.zoneFrom ?? 0, to: tape?.zoneTo ?? 0 }, said: label };
  if (!tape) return { ...base, last: null, before: words.none, value: '', after: '' };
  return {
    ...base, last: tape.now, ...(tape.then !== null && { first: tape.then }), ...(word && { word: word.text, ...((word.quiet || word.icon === 'minus') && { quiet: true }) }),
    before, value, after: `${after && ` ${after}`}${wasOf(was)}`,
  };
}

/** Softer is not better: the word says whether it is in the aim, never which way it went. Without a G the row is today's, by the rate. */
function landingOf(view: Insights, byRate: FormLine): FormRow {
  const { touchdown: { last10, first10 }, touchdownTo } = view.home.form, { value } = last10, rate = rowOf(byRate);
  if (value === null) return rate.last === null ? rate : { ...rate, after: `${rate.after}. G not recorded` };
  // As it is shown, or the word and the figure would not agree.
  const held = Number(value.toFixed(2)) <= touchdownTo, missing = untold(last10);
  return {
    id: byRate.id, name: byRate.name, word: held ? 'In your aim' : 'Outside your aim', ...(!held && { quiet: true }), ...(first10 !== null && { first: first10 }), last: value, scale: G_SCALE, aim: { from: G_SCALE.from, to: touchdownTo },
    said: `${byRate.name}: ${first10 === null ? '' : `${first10.toFixed(2)} over your first 10 flights, `}${value.toFixed(2)} G over your last ${last10.counted}.${missing ? ` ${missing}.` : ''}`,
    before: 'Landing', value: `${value.toFixed(2)} G`, after: `${wasOf(first10 === null ? null : first10.toFixed(2))}. ${byRate.tape ? `${byRate.value}${wasOf(byRate.was)}` : 'Landing rate not recorded'}`,
  };
}

/** What was burned is not measured: the plan's figure, and it says so. */
function fuelOf(view: Insights): FormRow {
  const burn = view.home.latest?.plan?.fuel.burnKg ?? null, base = { id: 'fuel', name: 'Fuel', last: null, scale: SHARE, aim: { from: 0, to: 0 }, said: '' };
  return burn === null ? { ...base, before: words.none, value: '', after: '' } : { ...base, before: 'Trip fuel, last flight', value: `${formatNumber(burn)} kg`, after: '', tag: 'plan' };
}

export function formOf(view: Insights): Form {
  const rows = [...formLines(view).map((line) => (line.id === 'touchdown' ? landingOf(view, line) : rowOf(line))), fuelOf(view)];
  return {
    signs: [
      ...(rows.some((r) => r.first !== undefined) ? [{ kind: 'before' as const, text: 'first 10 flights' }] : []),
      { kind: 'newest', text: view.flights === 1 ? 'your flight' : `last ${Math.min(view.flights, 10)}` }, { kind: 'band', text: 'your aim' },
    ],
    rows,
  };
}

/** The next full ten in a row and the next round number of hours. Empty where the core names none; the run comes once every flight is worked out. */
export function nextOf({ you: { next } }: Insights): Next[] {
  if (!next) return [];
  const { streak } = next;
  return [
    ...(streak ? [{ id: 'run', name: `${streak.landings === 10 ? 'Ten' : streak.landings} soft or good in a row`, left: `${streak.toGo} to go`, share: (streak.landings - streak.toGo) / streak.landings }] : []),
    { id: 'hours', name: `${formatNumber(next.hours)} hours`, left: `${formatNumber(next.toGo)} h to go`, share: (next.hours - next.toGo) / next.hours },
  ];
}
