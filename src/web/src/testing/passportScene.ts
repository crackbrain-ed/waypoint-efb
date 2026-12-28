// The rhythm as the scenes of the gallery hold it.
import { source } from './dom.ts';
import type { Insights } from '../state.ts';

const { chart, rhythmOf, words } = await source('/src/stage/insights/passport.ts') as typeof import('../stage/insights/passport.ts');
export function rhythm(view: Insights) {
  const drawn = rhythmOf(view);
  if (!drawn) return null;
  const { says, ...bars } = drawn;
  return { title: words.rhythm, says, bars: { ...chart, ...bars } };
}
export const drawnPassport = (view: Insights) => ({ rhythm: rhythm(view) });
