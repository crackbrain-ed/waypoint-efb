// The one sentence of a stage. Of several that have something to say the most urgent is said: a failed thing, the pilot's turn, a caution,
// what is at work, then a plain line.
import { warningSay } from '../brief.ts';
import type { Snapshot } from '../state.ts';
import { formatTime } from '../wire/format.ts';
import { live } from '../wire/select.ts';
import { oldText } from './old.ts';
import type { Page } from './values.ts';

const order = ['failed', 'turn', 'caution', 'working', 'plain'] as const;
export type Tone = (typeof order)[number];
export interface StageSentence { tone: Tone; icon: string | null; /** The app it is about: its sign stands in place of the icon. */ app?: string; text: string; second?: string; tag?: string; /** How much is done, 0 to 1, for the ring of what is at work. */ share?: number; /** How long it has been at work. */ time?: string }

/** Whether the first is at least as urgent. */
export const asUrgent = (a: StageSentence, b: StageSentence): boolean => order.indexOf(a.tone) <= order.indexOf(b.tone);

/** Of two that are as urgent, the first given. */
export function mostUrgent(...said: (StageSentence | null)[]): StageSentence | null {
  const there = said.filter((x) => x !== null);
  return order.flatMap((tone) => there.filter((x) => x.tone === tone))[0] ?? null;
}

/** Every reading is as old as the last one of the sim: its time, or null where nobody can say when. Undefined while the readings go on. */
export const allOldSince = (s: Snapshot, page: Page): string | null | undefined => (page.lost || live.sim(s) === 'paused' ? live.simReadAt(s) : undefined);

/** Nothing on the page is new any more, so nothing else is said. The time stands, and an age would stand with it: so the time of the values is said. */
export function notAnswering(s: Snapshot, page: Page): StageSentence {
  const at = allOldSince(s, page);
  return { tone: 'caution', icon: null, text: at ? `wayPoint isn't answering. The values were read at ${formatTime(at)}.` : "wayPoint isn't answering." };
}

/** The sim is paused. Something more urgent keeps its place, and this stands under it. */
export function withPause(s: Snapshot, page: Page, said: StageSentence | null): StageSentence | null {
  if (page.lost || live.sim(s) !== 'paused') return said;
  const at = allOldSince(s, page), text = at ? `Sim paused. The values are ${oldText(at, live.now(s), false)}.` : 'Sim paused.';
  if (!said || said.tone === 'plain') return { tone: 'plain', icon: 'paused', text };
  return { ...said, second: said.second ? `${said.second} ${text}` : text };
}

const icons = { turbulence: 'turbulence', storms: 'weather-storm' } as const;
/** The warning ahead on the route. Without a ground speed that is read now it has no minutes. */
export function warningSentence(s: Snapshot, page: Page): StageSentence | null {
  const w = live.warning(s), gs = live.groundSpeed(s);
  if (!w || page.lost) return null;
  return { tone: 'caution', icon: icons[w.kind], text: warningSay(w, gs?.state === 'ok' && typeof gs.value === 'number' ? gs.value : null) };
}
