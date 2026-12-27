// What the gallery draws the last 20 landings from: the page's own words and points.
import type { Insights } from '../state.ts';
import { source } from './dom.ts';

const { chart, last20, words } = await source('/src/stage/insights/last20.ts') as typeof import('../stage/insights/last20.ts');
const { chosenOf } = await source('/src/stage/logbook.ts') as typeof import('../stage/logbook.ts');
const { label, ...rest } = chart;

export const chartOf20 = { words: { ...words, title: words.title(0).replace('0', '#'), one: words.title(1) }, chart: rest, label: label(0).replace('last 0', 'last #') };
export const pointsOf20 = (view: Insights) => { const last = last20(view); return last && { ...last, leads: Object.fromEntries(last.points.map(({ id }) => [id, chosenOf(view, id)])) }; };
export const drawnLast20 = (view: Insights) => { const points = pointsOf20(view); return points ? { ...chartOf20, ...points } : undefined; };
