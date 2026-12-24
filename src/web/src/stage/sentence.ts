// The one sentence of a stage. Of several that have something to say the most urgent is said: a failed thing, the pilot's turn, a caution,
// what is at work, then a plain line.
import { warningSay } from '../brief.ts';
import type { Snapshot } from '../state.ts';
import { live } from '../wire/select.ts';
import type { Page } from './values.ts';

const order = ['failed', 'turn', 'caution', 'working', 'plain'] as const;
export type Tone = (typeof order)[number];
export interface StageSentence { tone: Tone; icon: string | null; text: string; second?: string; tag?: string }

/** Of two that are as urgent, the first given. */
export function mostUrgent(...said: (StageSentence | null)[]): StageSentence | null {
  const there = said.filter((x) => x !== null);
  return order.flatMap((tone) => there.filter((x) => x.tone === tone))[0] ?? null;
}

/** Nothing on the page is new any more, so nothing else is said. */
export const notAnswering: StageSentence = { tone: 'caution', icon: null, text: "wayPoint isn't answering." };

const icons = { turbulence: 'turbulence', storms: 'weather-storm' } as const;
/** The warning ahead on the route. Without a ground speed that is read now it has no minutes. */
export function warningSentence(s: Snapshot, page: Page): StageSentence | null {
  const w = live.warning(s), gs = live.groundSpeed(s);
  if (!w || page.lost) return null;
  return { tone: 'caution', icon: icons[w.kind], text: warningSay(w, gs?.state === 'ok' && typeof gs.value === 'number' ? gs.value : null) };
}
