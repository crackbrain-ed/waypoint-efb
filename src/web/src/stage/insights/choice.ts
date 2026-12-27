// What is chosen over an answer: the type, how many flights and what they are split by. It stands in the address as the core reads it, and what the
// core gave stays named by what it was asked for: a slow or a failed answer never stands under a choice it is not of.
import type { Question, Sub } from '../../book.ts';
import { numberText, plural } from '../../insights.ts';
import type { AnswerAsk, Asked, Insights, SplitBy } from '../../state.ts';
import { typeName } from './answers/words.ts';

export const words = {
  type: 'Type', flying: 'Flying the', pick: 'Choose a type', range: 'Flights', split: 'Split by', waits: 'No answer yet',
  cant: "wayPoint can't show this answer", cantWhy: 'The address asks for something that this question or your flights do not have.', cantType: 'The address names a type that none of your flights has. These are the answers for the type flown last.', plain: 'Show it without this choice',
};
/** The questions that are answered for one type, those of so many flights, and those that can be split. */
const SPLIT: Question[] = ['landing', 'runway', 'stable', 'descent'], RANGED: Question[] = [...SPLIT, 'plan'], OF_TYPE: Question[] = [...RANGED, 'wind', 'night'];
export const isOfType = (id: Question) => OF_TYPE.includes(id);
const FIRST = { range: '20', split: 'wind' };

type Chosen = Pick<Sub, 'type' | 'range' | 'split'>;
export const hasChoice = ({ type, range, split }: Chosen) => [type, range, split].some((c) => c !== undefined);
export const isWhole = ({ type, range, split }: Chosen) => ![type, range, split].includes('');
export const askOf = (id: Question, { type, range = RANGED.includes(id) ? FIRST.range : undefined, split = SPLIT.includes(id) ? FIRST.split : undefined }: Chosen): AnswerAsk =>
  ({ ...(type !== undefined && { type }), ...(range !== undefined && { range }), ...(split !== undefined && { split }) });
/** The answer of its row on Insights: the type flown last, and its last 20. */
export const isOfRow = ({ type, range = FIRST.range }: Chosen, view: Insights) => (type === undefined || type === view.answers.type) && range === FIRST.range;

export interface Option { id: string; text: string }
/** Nothing to choose with one type. */
export function typesOf(view: Insights): Option[] {
  const flown = new Set(view.logbook.map((r) => r.aircraft)), types = view.types.filter((t) => t.key && flown.has(t.key));
  return types.length > 1 ? types.map((t) => ({ id: t.key, text: t.name ?? t.key })) : [];
}
/** Only those that show other flights. */
export const rangesOf = ({ ranges, flights }: Asked): Option[] => (ranges.length > 1 ? ranges.map((id) => ({ id, text: id === 'all' ? `All ${numberText(flights)}` : `Last ${id}` })) : []);
/** With 30 flights the last 50 are all of them. */
export const rangeIn = ({ ranges }: Asked, range: string) => (ranges.some((r) => r === range) ? range : ranges.at(-1) ?? null);
const BY: Record<SplitBy, string> = { wind: 'Wind across', to: 'Airport', down: 'Start of descent', len: 'Length', eve: 'Hour of Start', reg: 'Airframe', app: 'Approach' };
export const splitsOf = ({ splits }: Asked): Option[] => splits.map((id) => ({ id, text: BY[id] }));
export const byText = (by: SplitBy) => BY[by].toLowerCase().replace('start', by === 'eve' ? 'Start' : 'start');

/** Which flights an answer is of: "Your last 20 flights with the XTWN", "All 178 flights with the XTWN". */
export function ofSay({ type, range, flights }: Pick<Asked, 'type' | 'range' | 'flights'>, view: Insights): string {
  const withType = type === null ? '' : ` with the ${typeName(view, type)}`, n = range === null || range === 'all' ? flights : Math.min(Number(range), flights);
  return n < flights ? `Your last ${n} flights${withType}` : n === 1 ? `Your only flight${withType}` : `All ${numberText(n)} flights${withType}`;
}
/** Under the choices. What stands while others are read, or can't be, is said to be the old. */
export const standsSay = (of: string, now: 'told' | 'reading' | 'unread') => {
  const still = of.charAt(0).toLowerCase() + of.slice(1);
  return now === 'told' ? `${of}.` : now === 'reading' ? `Reading. Until then these are still ${still}.` : `These are still ${still}.`;
};
export const typeSay = (view: Insights, type: string) => `${plural(view.logbook.filter((r) => r.aircraft === type).length, 'flight')} with the ${typeName(view, type)}`;
