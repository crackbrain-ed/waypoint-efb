// What is inside a part of the evening: the steps before off blocks, a taxi beside the earlier ones at its airport, the air time with its wind,
// and the four parts of the sum. The minutes and the middles are the core's (Insights/EveningAccount.cs, InsideParts.cs).
import { plural } from '../../insights.ts';
import { CHECK_AGAIN } from '../../phrases.ts';
import type { Account, AccountPart, FlightPage, TaxiInside, ToldSide, UsualOfFlight } from '../../state.ts';
import { formatNumber } from '../../wire/format.ts';
import { stepsOf } from './evenings.ts';
import { alongText, unknown, whyOf } from './flight.ts';
import { lateBy, measures, signed } from './measures.ts';
import { NAMES, partsOf, whyNot, type PartId } from './slip.ts';
import { having, wayTo, type Way } from './ways.ts';

export const insideWords = { unread: "The flights beside it were not read.", again: CHECK_AGAIN, few: 'too few to say', all: 'Over all aircraft.' };
/** From so many evenings on a step has its middle, and from so many flights a taxi (Insights/InsightsRules.cs). */
const MIDDLE_FROM = 8;

/** `ways`: from a number in `under` to its flights. */
export interface InsideRow { id: string; name: string; text: string; under?: string; ways?: Way[] }
export interface Inside { steps: ReturnType<typeof stepsOf> | null; rows: InsideRow[]; notes: string[] }

const minutes = (n: number | null) => (n === null ? unknown : `${formatNumber(n)} min`);
const toCome = (flights: number) => `The middle comes when your older flights are worked out: ${plural(flights, 'flight')} to go.`;

function beforeOf(account: Account, page: FlightPage | null): Inside {
  const told = stepsOf(account, page?.inside.steps ?? []), evenings = Math.max(0, ...(page?.inside.steps ?? []).map((s) => s.of));
  const wait = !page ? [] : page.inside.toGo ? [toCome(page.inside.toGo)] : told.note === null ? [`The middle of each step shows after ${MIDDLE_FROM} evenings, over all aircraft. ${evenings} so far.`] : [];
  return { steps: told, rows: [], notes: wait };
}
function taxiOf(part: AccountPart, pushback: number | null, there: TaxiInside | null): Inside {
  const rows: InsideRow[] = pushback === null || part.took === null ? [] : [{ id: 'pushback', name: 'Pushback', text: `${pushback} of the ${part.took} min` }];
  if (!there) return { steps: null, rows, notes: [] };
  const { airport, plan, middle: { value, count, of, toGo }, longest, sets } = there, counted = count === of ? 'of ' : `of ${count} of the `;
  rows.push({ id: 'plan', name: 'Plan', text: minutes(plan), ...(plan === null && part.reason && { under: whyNot(part.reason) }) });
  if (airport === null) return { steps: null, rows, notes: ['The airport is not known, so nothing is compared.'] };
  rows.push({
    id: 'middle', name: `At ${airport}, the middle`, text: value !== null ? minutes(value) : toGo ? 'still to come' : insideWords.few, under: `${counted}${plural(of, 'flight')}`, ...having(wayTo(sets, 'middle.of', of, counted)),
  });
  if (longest !== null) rows.push({ id: 'longest', name: 'Longest there', text: minutes(longest) });
  return { steps: null, rows, notes: [toGo ? toCome(toGo) : `Your flights there before this one. ${insideWords.all}`] };
}

const PIECES: Record<string, string> = { wind: 'The wind', rest: 'The rest', paused: 'Paused' };
function airOf(part: AccountPart, usual: UsualOfFlight, page: FlightPage | null): Inside {
  const side = ({ value }: ToldSide) => (value === null ? unknown : alongText(value)), descent = usual.measures.find((m) => m.id === 'descent');
  const rows: InsideRow[] = part.inside.map(({ id, shown }) => ({ id, name: PIECES[id] ?? id, text: shown === null ? unknown : `${signed(shown)} min`, ...(id === 'wind' && page && { under: `told ${side(page.wind.told)}, met ${side(page.wind.met)}` }) }));
  if (descent) rows.push({ id: 'descent', name: measures.descent.name, text: descent.value === null ? unknown : measures.descent.figure(descent.value, true), ...(descent.value === null && { under: whyOf(descent.reason) }) });
  if (page) { const { value, reason } = page.inside.level; rows.push({ id: 'level', name: 'Level on the way down', text: value === null ? unknown : value ? minutes(value) : 'none', ...(value === null && { under: whyOf(reason) }) }); }
  const { whole } = part;
  return { steps: null, rows, notes: !whole ? [] : [whole === 'goAround' ? 'There was a go-around, so wind and the rest are not split.' : `Wind and the rest are not split. ${whyNot(whole)}`] };
}
function sumOf(account: Account): Inside {
  const parts = partsOf(account);
  // Its sentence says why.
  if (account.parts.every((p) => p.shown === null)) return { steps: null, rows: [], notes: [] };
  return { steps: null, notes: [], rows: [
    ...(Object.keys(parts) as PartId[]).map((id) => ({ id, name: NAMES[id], text: parts[id].shown === null ? unknown : `${signed(parts[id].shown!)} min` })),
    { id: 'sum', name: 'On stand', text: account.atStand === null ? unknown : lateBy(account.atStand, 'on time') },
  ] };
}
/** `page` null: it is not read yet, or can't be; what the last flight has of itself is there all the same. */
export function insideOf(id: PartId | 'stand', { account, usual }: { account: Account; usual: UsualOfFlight }, page: FlightPage | null): Inside {
  const parts = partsOf(account);
  if (id === 'stand') return sumOf(account);
  if (id === 'before') return beforeOf(account, page);
  if (id === 'air') return airOf(parts.air, usual, page);
  return id === 'out' ? taxiOf(parts.out, account.pushback, page && page.inside.taxiOut) : taxiOf(parts.in, null, page && page.inside.taxiIn);
}
/** The sum alone needs nothing of the flight's page. */
export const needsPage = (id: PartId | 'stand') => id !== 'stand';
