// The rhythm as the scenes of the gallery hold it.
import { source } from './dom.ts';
import type { Insights } from '../state.ts';

const { chart, rhythmOf, words } = await source('/src/stage/insights/passport.ts') as typeof import('../stage/insights/passport.ts');
export function drawnPassport(view: Insights) {
  const { says: week, ...bars } = rhythmOf(view);
  return {
    rhythm: { title: words.rhythm, link: words.evenings, says: week, bars: { ...chart, ...bars } },
  };
}
