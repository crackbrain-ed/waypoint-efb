// The tab You as its scene of the gallery holds it.
import type { Insights } from '../state.ts';
import { source } from './dom.ts';

const { words, youOf } = await source('/src/stage/insights/you.ts') as typeof import('../stage/insights/you.ts');
const { measured } = await source('/src/stage/insights/measured.ts') as typeof import('../stage/insights/measured.ts');
const log = await source('/src/stage/logbook.ts') as typeof import('../stage/logbook.ts');
export const drawnYou = (view: Insights) => ({ words, how: measured, left: log.leftOut(view), start: log.words.none, first: log.words.first, you: view.flights || view.imported ? youOf(view) : null });
