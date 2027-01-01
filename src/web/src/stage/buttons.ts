// The buttons of a stage: at most one filled, one quiet and one text link. There is one place for each, so a second has nowhere to go.
import type { Snapshot } from '../state.ts';
import { live } from '../wire/select.ts';
import type { Page } from './values.ts';

/** `press` is its id in the maps (wire/presses), `args` what that press is sent with. */
export interface StageButton { press: string; label: string; icon: string | null; /** What a screen reader says in place of the label, where another button has the same one. */ name?: string; args: Record<string, unknown>; disabled: boolean; /** wayPoint is at it already, by the core's word. */ busy?: true; /** It can't be taken back, so a phone asks once more. */ again?: true; /** A press that has to be done before this one goes out. */ first?: 'away.cancel' }
export interface StageButtons { filled: StageButton | null; quiet: StageButton | null; link: StageButton | null }

/** Only where the core allows it. It opens the core's own ask, and nothing is left before that is answered. */
export function stepAway(s: Snapshot, page: Page): StageButton | null {
  const flight = live.flightId(s);
  return flight && live.mayStepAway(s) && !live.away(s) ? { press: 'away.leave', label: 'Step away', icon: 'coffee', args: { flight }, disabled: page.lost } : null;
}
