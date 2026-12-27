// The flights behind the numbers of the core's example logbook, as the core counted them (tests/fixtures/insights-sets), for the tests that press the numbers.
import { readFileSync } from 'node:fs';
import type { FlightSetView, Insights } from '../state.ts';

export type Kept = Record<string, string>;
export const keptSets = (name: string): Kept => JSON.parse(readFileSync(new URL(`../../../../tests/fixtures/insights-sets/${name}.json`, import.meta.url), 'utf8')) as Kept;

/** A set as the core tells it, of flights that are named. Without the middles unless they are given. */
export const setOf = (set: string, ids: string[], more: Partial<FlightSetView> = {}): FlightSetView => ({ set, count: ids.length, ids, cantTell: 0, toCome: [], type: null, these: null, others: null, unread: 0, ...more });
/** What the core answers: a set that it does not know is refused as it refuses it. */
export const answersFor = (view: Insights, kept: Kept) => async (set: string): Promise<FlightSetView> => {
  if (!(set in kept)) throw Object.assign(new Error('wayPoint does not know these flights.'), { status: 400, code: 'unknown-set' });
  return setOf(set, kept[set].split(' ').filter(Boolean).map((at) => view.logbook[Number(at)].id));
};
