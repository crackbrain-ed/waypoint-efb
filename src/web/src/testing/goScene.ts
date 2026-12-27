// The third part of Insights as the scenes of the gallery hold it.
import type { Insights } from '../state.ts';
import { source } from './dom.ts';
import { airports } from './logbookViews.ts';

const { goOf, words } = await source('/src/stage/insights/go.ts') as typeof import('../stage/insights/go.ts');
const { airportLine } = await source('/src/airports.ts') as typeof import('../airports.ts');
const nameOf = (code: string) => airportLine(airports.find((a) => a.icao === code));
/** `free`: Fly shows its form, so an idea has its press. */
export const drawnGo = (view: Insights, free: boolean) => { const go = goOf(view, nameOf); return go && { ...go, ...(free && go.kind === 'next' && { plan: words.plan }) }; };
