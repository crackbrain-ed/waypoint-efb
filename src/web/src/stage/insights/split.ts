// The flights of an answer in groups, each with its value. Of many splits one always finds something by chance, so values and counts stand side by side:
// no group is named before another, no difference is told and none is marked.
import { numberText, plural } from '../../insights.ts';
import type { Asked, Insights, SplitBy, SplitGroup } from '../../state.ts';
import { formatNumber } from '../../wire/format.ts';
import { byText, ofSay } from './choice.ts';
import { lateBy } from './measures.ts';
import { conditionSay } from './conditions.ts';
import { countedFor, having, wayTo, type Way } from './ways.ts';

export type SplitQuestion = 'landing' | 'runway' | 'stable' | 'descent';
export const words = { title: 'Split', others: 'All other airports', none: 'no flight', few: 'too few to say', toGo: 'not worked out yet', noValue: 'not recorded', each: 'a flight', middle: 'the middle, from 8 flights on' };
/** So many airframes stand there at first: a fleet can have a hundred. */
export const MOST = 8;

const feet = (v: number) => `${formatNumber(Math.abs(Math.round(v)))} ft${v < 0 ? ' before' : ''}`;
const VALUES: Record<SplitQuestion, { what: string; say: (value: number, of: number) => string }> = {
  landing: { what: 'Touchdown', say: (g) => `${g.toFixed(2)} G` },
  runway: { what: 'Past the threshold', say: feet },
  stable: { what: 'Stable at 1,000 ft', say: (n, of) => `${n} of ${of} stable` },
  descent: { what: 'Start of descent against the plan', say: (minutes) => lateBy(Math.round(minutes), 'on the plan') },
};
export interface SplitRow {
  id: string; name: string;
  count: { text: string; ways?: Way[] };
  figure: string; quiet?: true;
  /** What is drawn: a part of all, or each flight with the middle. */
  share?: { count: number; of: number };
  values?: { each: number[]; middle: number | null; said: string };
}
const leastMost = (values: readonly number[], say: (value: number) => string) => { const [from, to] = [Math.min(...values), Math.max(...values)].map(say); return from === to ? `${from} each.` : `From ${from} to ${to}.`; };

function rowOf(id: SplitQuestion, by: SplitBy, { id: value, count, middle, values, sets }: SplitGroup, view: Insights): SplitRow {
  const { say } = VALUES[id], told = middle.value === null ? null : say(middle.value, middle.count);
  const name = value === null ? words.others : conditionSay(by, value, view), row = { id: value ?? '', name: name.charAt(0).toUpperCase() + name.slice(1) };
  if (!count) return { ...row, count: { text: words.none }, figure: '', quiet: true };
  const less = id !== 'stable' && middle.count > 0 && middle.count < count ? `, ${numberText(middle.count)} with a value` : '';
  return {
    ...row, count: { text: `${plural(count, 'flight')}${less}`, ...having(countedFor(`the split by ${byText(by)}`, wayTo(sets, 'count', count))) },
    ...(told === null ? { figure: middle.toGo ? words.toGo : middle.count ? words.few : words.noValue, quiet: true as const } : { figure: told }),
    ...(id === 'stable' ? middle.value !== null && { share: { count: middle.value, of: middle.count } } : values.length > 0 && { values: { each: values, middle: middle.value, said: leastMost(values, (v) => say(v, 1)) } }),
  };
}

/** In place of what is over the groups while others are read, or can't be: these are still the old. */
export function stillSplit(id: SplitQuestion, asked: Asked, view: Insights, now: 'reading' | 'unread'): string {
  const of = ofSay(asked, view), still = `by ${byText(asked.split!.by)}, over ${of.charAt(0).toLowerCase()}${of.slice(1)}.`;
  return `${VALUES[id].what}. ${now === 'reading' ? 'Reading. Until then these' : 'These'} groups are still ${still}`;
}

export interface SplitDrawn { what: string; rows: SplitRow[]; /** The shown ones while there are more. */ few: { ids: string[]; all: string } | null; signs: { each: string; middle: string | null } | null; notes: string[] }
/** Null: nothing to split, as under 10 flights. */
export function splitDrawn(id: SplitQuestion, asked: Asked, view: Insights): SplitDrawn | null {
  const { split } = asked;
  if (!split?.groups) return null;
  const { by, groups, cantTell, toCome } = split, rows = groups.map((g) => rowOf(id, by, g, view));
  // The order stays the core's: only which of them stand there goes by their flights.
  const most = by === 'reg' && groups.length > MOST ? [...groups].sort((a, b) => b.count - a.count).slice(0, MOST).map((g) => g.id ?? '') : null;
  return {
    what: `${VALUES[id].what}. ${ofSay(asked, view)}, by ${byText(by)}.`, rows, few: most && { ids: most, all: `Show all ${groups.length} airframes` },
    signs: rows.some((r) => r.values) ? { each: words.each, middle: rows.some((r) => r.values && r.values.middle !== null) ? words.middle : null } : null,
    notes: [
      ...(cantTell ? [`wayPoint doesn't know where ${plural(cantTell, 'flight')} ${cantTell === 1 ? 'belongs, so it is' : 'belong, so they are'} in no group.`] : []),
      ...(toCome ? [`${plural(toCome, 'flight')} ${toCome === 1 ? 'is' : 'are'} still being worked out and in no group yet.`] : []),
      `Groups of flights differ by chance too, so no difference is named here: it says what goes together, not why.`,
    ],
  };
}
