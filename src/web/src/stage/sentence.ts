// The one sentence of a stage. Of several that have something to say the most urgent is said: a failed thing, the pilot's turn, a caution,
// what is at work, then a plain line.
import { warningSay } from '../brief.ts';
import { TRY_AGAIN, UNANSWERED } from '../phrases.ts';
import type { Snapshot } from '../state.ts';
import { screenStage } from '../flightScreen.ts';
import { waitingForFlight } from '../viewModel.ts';
import { formatTime } from '../wire/format.ts';
import { live } from '../wire/select.ts';
import { oldText, sinceText } from './old.ts';
import { notSaved } from './trouble.ts';
import type { Page } from './values.ts';

const order = ['failed', 'turn', 'caution', 'working', 'plain'] as const;
export type Tone = (typeof order)[number];
export interface StageSentence { tone: Tone; icon: string | null; /** The app it is about: its sign stands in place of the icon. */ app?: string; text: string; second?: string; tag?: string; /** The kind of state, for who can't see its sign. */ state?: string; /** How much is done, 0 to 1, for the ring of what is at work. */ share?: number; /** How long it has been at work. */ time?: string; /** The second line says only how it ends. With little room it is left to the list of the step's stop, which has it too. */ ends?: true }

/** Whether the first is at least as urgent. */
export const asUrgent = (a: StageSentence, b: StageSentence): boolean => order.indexOf(a.tone) <= order.indexOf(b.tone);

/** Of two that are as urgent, the first given. */
export function mostUrgent(...said: (StageSentence | null)[]): StageSentence | null {
  const there = said.filter((x) => x !== null);
  return order.flatMap((tone) => there.filter((x) => x.tone === tone))[0] ?? null;
}

/** The sim is there and sends nothing any more. One that has no flight yet is not silent. */
export const silent = (s: Snapshot): boolean => live.sim(s) === 'noData' && !waitingForFlight(s);
/** Nothing comes from the sim: what was ahead by its last place is not said to be ahead now. */
export const unheard = (s: Snapshot): boolean => live.sim(s) === 'off' || silent(s);
const stands = (s: Snapshot): boolean => live.sim(s) === 'paused' || silent(s);

/** Every reading is as old as the last one of the sim: its time, or null where nobody can say when. Undefined while the readings go on. */
export const allOldSince = (s: Snapshot, page: Page): string | null | undefined => (page.lost || stands(s) ? live.simReadAt(s) : undefined);

/** There is a fault in what draws it. */
export const CANT_SHOW = { page: "This page can't be shown.", part: "This part can't be shown." } as const;
/** The code of a page did not come, or is not there yet. */
export const noPage = (why: 'failed' | 'late') => ({ tone: why === 'failed' ? 'failed' as const : 'caution' as const, text: why === 'failed' ? "This page can't be loaded." : 'This page is not loaded yet.', press: { press: 'page.again', label: TRY_AGAIN } });
/** Nothing on the page is new any more, so nothing else is said but that the flight was not being saved. The time stands, and an age would stand with it: so the time of the values is said. */
export function notAnswering(s: Snapshot, page: Page): StageSentence {
  const at = allOldSince(s, page), second = notSaved(s);
  return { tone: 'caution', icon: null, text: at ? `wayPoint isn't answering. The values were read at ${formatTime(at)}.` : UNANSWERED, ...(second && { second }) };
}

/** While the flight is open and saved it is kept. Before it has moved there is nothing to keep. */
const listens = (s: Snapshot): string => (screenStage(s) !== 'prepare' && live.recorder(s) !== 'failed' && live.status(s) === 'open' ? 'The flight is kept, and wayPoint keeps listening for the sim.' : 'wayPoint keeps listening for the sim.');

/** How fast the sim runs against the pilot's clock, where that is not as fast. */
export const rateNow = (s: Snapshot): number | null => { const r = live.simRate(s); return r?.state === 'ok' && typeof r.value === 'number' ? r.value : null; };

/** Moved by hand, the aircraft has no stage: the one that stands there is the last one flown. */
function slewed(s: Snapshot, said: StageSentence | null, keep: boolean): StageSentence | null {
  const text = 'Slew is on. Stages are not judged.', slew = live.slew(s);
  if (slew?.state !== 'ok' || slew.value !== true) return said;
  return !said || (said.tone === 'plain' && !keep) ? { tone: 'plain', icon: null, text } : { ...said, second: [said.second, text].filter(Boolean).join(' ') };
}

/** The sim is paused, or silent. Something more urgent keeps its place, and this stands under it. So does what a time away says (`keep`). */
export function withPause(s: Snapshot, page: Page, said: StageSentence | null, keep = false): StageSentence | null {
  if (page.lost) return said;
  if (!stands(s)) return slewed(s, said, keep);
  const at = allOldSince(s, page), quiet = silent(s), age = at && oldText(at, live.now(s), false), long = quiet ? sinceText(live.simReadAt(s)!, live.now(s)) : null, second = quiet ? listens(s) : undefined;
  const text = quiet ? `No reading from MSFS for ${long}.` : age ? `Sim paused. The values are ${age}.` : 'Sim paused.';
  if (!said || (said.tone === 'plain' && !keep)) return { tone: 'plain', icon: quiet ? 'stale' : 'paused', text, ...(second && { second }) };
  return { ...said, second: [said.second, text, second].filter(Boolean).join(' ') };
}

const icons = { turbulence: 'turbulence', storms: 'weather-storm' } as const;
/** The warning ahead on the route. Without a ground speed that is read now it has no minutes. */
export function warningSentence(s: Snapshot, page: Page): StageSentence | null {
  const w = live.warning(s), gs = live.groundSpeed(s);
  if (!w || page.lost || unheard(s)) return null;
  return { tone: 'caution', icon: icons[w.kind], text: warningSay(w, gs?.state === 'ok' && typeof gs.value === 'number' ? gs.value : null, rateNow(s) ?? 1) };
}
