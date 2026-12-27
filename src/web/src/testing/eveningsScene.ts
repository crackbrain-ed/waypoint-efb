// The tab Evenings as its scene of the gallery holds it.
import type { Insights } from '../state.ts';
import { source } from './dom.ts';
import { rhythm } from './passportScene.ts';

const { dotsLabel, dotWords, eveningsOf, lineWords, stepWords, words } = await source('/src/stage/insights/evenings.ts') as typeof import('../stage/insights/evenings.ts');
const { measured } = await source('/src/stage/insights/measured.ts') as typeof import('../stage/insights/measured.ts');
const log = await source('/src/stage/logbook.ts') as typeof import('../stage/logbook.ts');
export const said = { words, lineWords, open: words.open, steps: stepWords, dots: dotWords, measured, first: log.words.first, start: log.words.none };
export function drawnEvenings(view: Insights) {
  const tab = eveningsOf(view), chart = tab?.bars.chart;
  return { left: log.leftOut(view), tab: tab && { ...tab, bars: { ...tab.bars, chart: chart && { ...chart, label: dotsLabel(chart.points.length) } } }, ...(tab && rhythm(view) && { rhythm: rhythm(view) }) };
}
