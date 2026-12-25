// The tab Evenings as its scene of the gallery holds it.
import type { Insights } from '../state.ts';
import { source } from './dom.ts';

const { barWords, eveningsOf, lineWords, words } = await source('/src/stage/insights/evenings.ts') as typeof import('../stage/insights/evenings.ts');
const { measured } = await source('/src/stage/insights/measured.ts') as typeof import('../stage/insights/measured.ts');
const log = await source('/src/stage/logbook.ts') as typeof import('../stage/logbook.ts');
export const said = { words, lineWords, barWords, measured, first: log.words.first, start: log.words.none };
export const drawnEvenings = (view: Insights) => ({ left: log.leftOut(view), tab: eveningsOf(view) });
