// The part "For the next flight" and the page of the goals as the scenes of the gallery hold them.
import type { Insights } from '../state.ts';
import { source } from './dom.ts';
import { goalViews, newer, REFUSED } from './focusViews.ts';

const focus = await source('/src/stage/insights/focus.ts') as typeof import('../stage/insights/focus.ts');
const { parts } = await source('/src/pages/logbook/tab.ts') as typeof import('../pages/logbook/tab.ts');
const { change, make, open, title } = focus.words;
/** A question that has no page yet has no way there. */
const made = (q: string) => parts.some((p) => p.id === 'answer' || p.answers === q);
export function drawnFocus(view: Insights) {
  const { goals, ...rest } = focus.focusSay(view);
  return { words: { title, change, make, open }, ...rest, goals: goals.map(({ ask, ...g }) => ({ ...g, ask: made(ask.q) ? ask.text : null })) };
}
export function drawnGoal({ view: of, first, stale }: (typeof goalViews)[string]) {
  const view = of(), { coaching } = view, begun = focus.draftOf(coaching), draft = first ? focus.withFirst(begun, first) : begun;
  return {
    words: focus.words, ...focus.goalPage(view), first: draft.first ?? focus.NONE, ...(draft.first && { second: focus.secondOf(draft), seconds: focus.secondOptions(coaching, draft) }),
    ...(focus.hasBand(draft) && { band: focus.bandChoice(draft.band), bands: focus.bandOptions(coaching) }), ...(stale && { said: { why: REFUSED, now: focus.nowSay(newer(view)) } }),
  };
}
