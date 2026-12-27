// The tab You as its scene of the gallery holds it.
import type { Insights } from '../state.ts';
import { source } from './dom.ts';
import { airports } from './logbookViews.ts';

const { words, youOf } = await source('/src/stage/insights/you.ts') as typeof import('../stage/insights/you.ts');
const { measured } = await source('/src/stage/insights/measured.ts') as typeof import('../stage/insights/measured.ts');
const log = await source('/src/stage/logbook.ts') as typeof import('../stage/logbook.ts');
const { words: titles, yearOf } = await source('/src/stage/insights/year.ts') as typeof import('../stage/insights/year.ts');
const { airportLine } = await source('/src/airports.ts') as typeof import('../airports.ts');
const nameOf = (code: string) => airportLine(airports.find((a) => a.icao === code));
export const drawnYear = (view: Insights, key?: string) => ({ words: titles, how: measured, year: yearOf(view, key) });
export const drawnYou = (view: Insights) => ({ words, titles, how: measured, left: log.leftOut(view), start: log.words.none, first: log.words.first, you: view.flights || view.imported ? youOf(view, nameOf) : null });
