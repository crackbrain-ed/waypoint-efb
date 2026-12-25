// The connection to the network ended in flight without wayPoint's doing: the sentence, the way back, and what is known of it.
import type { Snapshot } from '../state.ts';
import { isAirline } from '../viewModel.ts';
import { formatTime } from '../wire/format.ts';
import { say } from '../wire/names.ts';
import { live } from '../wire/select.ts';
import type { StageButton } from './buttons.ts';
import { row, type StageRow } from './more.ts';
import type { StageSentence } from './sentence.ts';
import type { Page } from './values.ts';

/** The core asks what to do about it. Its other steps, and one that says more than that, are the time away's own. */
const asked = (s: Snapshot) => { const a = live.away(s); return a?.unasked && a.step === 'away' && !a.quiet && !a.observer && !a.notSaved ? a : null; };
/** Something of a time away that has its place elsewhere. */
export const awayElsewhere = (s: Snapshot): boolean => !!live.away(s) && !asked(s);
export const dropped = (s: Snapshot): boolean => !!asked(s) || (!live.away(s) && !!live.offSince(s));

/** Only where the core takes the press. */
export function reconnect(s: Snapshot, page: Page): StageButton | null {
  const flight = live.flightId(s);
  return flight && asked(s) ? { press: 'net.reconnect', label: 'Connect again', icon: 'refresh', args: { flight, press: 'back' }, disabled: page.lost } : null;
}
export function stayOff(s: Snapshot, page: Page): StageButton | null {
  const flight = live.flightId(s);
  return flight && asked(s) ? { press: 'away.stay', label: 'Stay off', icon: null, args: { flight }, disabled: page.lost } : null;
}

const ifGone = {
  files: 'If the plan is gone, wayPoint files it once.', asks: 'If there is no plan, wayPoint asks before it files one.',
  filed: 'wayPoint has filed the plan once already and does not file it again.', byHand: 'If the plan is gone, you file it yourself.',
};
export function droppedSentence(s: Snapshot): StageSentence | null {
  if (!dropped(s)) return null;
  return { tone: 'caution', icon: 'headset', text: say('{network} connection lost.'), ...(!asked(s) && { second: say('Check {client} and connect again.') }) };
}
export function droppedRows(s: Snapshot): StageRow[] {
  if (!dropped(s)) return [];
  const a = asked(s), since = a?.since ?? live.offSince(s);
  return [
    row('atc.lost', say('Off {network}'), a?.sinceUnknown || !since ? "Can't tell since when: wayPoint was not watching." : `since ${formatTime(since)}`),
    row('atc.lost', 'Why', ["wayPoint doesn't see why the connection ended.", a?.noPlugin && a.why].filter(Boolean).join(' ')),
    ...(a ? [row('atc.lost', 'Connect again', a.noPlugin ? say('wayPoint checks who is online, then shows what to enter in {client}.')
      : [say('wayPoint connects {client} again and looks for your flight plan.'), a.ifGone && ifGone[a.ifGone]].filter(Boolean).join(' '))] : []),
    ...(isAirline(live.start(s)?.scenario) ? [row('atc.lost', 'Your airline', say('It may not count time off {network}.'))] : []),
  ];
}
