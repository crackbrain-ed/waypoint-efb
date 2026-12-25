// A flight that nobody started: wayPoint tracks it by itself, and started nothing else. Said until the climb is over, as on the page of today.
import type { Snapshot } from '../state.ts';
import { formatTime } from '../wire/format.ts';
import { live } from '../wire/select.ts';
import { row, type StageRow } from './more.ts';
import { silent, type StageSentence } from './sentence.ts';

const LATER: readonly string[] = ['cruise', 'descent', 'approach', 'taxiIn', 'onStand'];
const since = (s: Snapshot): string | null => (live.status(s) === 'open' && live.active(s) && !live.start(s) && !live.stages(s)?.some((e) => LATER.includes(e.id)) ? formatTime(live.startedAt(s)!) : null);

/** Where nothing else is to be said. */
export function byItself(s: Snapshot): StageSentence | null {
  const at = since(s);
  return at ? { tone: 'plain', icon: 'record', text: `wayPoint started tracking by itself at ${at}.`, second: 'Nothing else was started.' } : null;
}
export function selfRows(s: Snapshot): StageRow[] {
  const at = since(s);
  return at ? [row('more.itself', 'Tracking', `Started by itself at ${at}, with no flight open. Nothing else was started.`)] : [];
}
/** Since when the sim sends nothing, and what that means for the values. */
export const silentRows = (s: Snapshot): StageRow[] => (silent(s) ? [row('more.why', 'Values', `MSFS isn't sending data since ${formatTime(live.simSince(s))}. Values read from the sim stopped at that moment.`)] : []);
