// The flight plan is no longer on the network, before the pilot connects. Until it is answered this is the one question of the flight, at the stop
// where it is filed. Whether it is asked, and what can be pressed, is the core's.
import type { Snapshot } from '../state.ts';
import { say } from '../wire/names.ts';
import { live } from '../wire/select.ts';
import type { AskPress } from './asks.ts';
import type { StageStep } from './step.ts';
import { kinds } from './stepNote.ts';

/** Null while nothing is asked of it. */
export function planGoneStep(s: Snapshot, flight: string, lost: boolean): StageStep | null {
  const its = live.planGone(s);
  if (!its) return null;
  const go = (press: string, label: string, icon: string, args: object = {}): AskPress => ({ press, label, icon, args: { flight, ...args }, disabled: lost });
  const files = [its.presses.includes('fileAgain') && go('dis.fileAgain', 'File it again', 'refresh'), its.presses.includes('fileMyself') && go('dis.filingOpen', 'File it myself', 'external', { site: true })].filter((p) => p !== false);
  return {
    key: 'planGone', stop: 'file', act: null, look: 'turn', activity: null, steps: [{ name: 'Flight plan', state: 'turn' }], quiet: null, copies: [],
    sentence: { ...kinds.needs, icon: 'needs-you', text: say('Your flight plan is no longer on {network}.'), second: 'Without it, controllers see no plan for you.' },
    filled: files[0] ?? null, ways: [...files.slice(1), { ...go('dis.withoutFiling', 'Go on without it', 'skipped'), again: true }],
  };
}
