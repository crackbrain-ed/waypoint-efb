// The six choices as the scenes of the gallery hold them: on Flights, and on the page of a set.
import type { Insights } from '../state.ts';
import { source } from './dom.ts';

const set = await source('/src/stage/insights/set.ts') as typeof import('../stage/insights/set.ts');
export const drawnPickers = (conditions: ReturnType<typeof set.conditionsOf>, view: Insights) => (view.logbook.length < set.PICKERS_FROM ? null : set.pickersOf(conditions ?? {}, view));
export const choiceWords = () => ({ choose: set.words.choose, any: set.words.any, find: set.words.find, searchFrom: set.SEARCH_FROM, list: set.list });
