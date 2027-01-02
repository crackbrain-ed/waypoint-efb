// The connection to the network ended in flight without wayPoint's doing: the sentence, the way back, and what is known of it.
import type { AwayView, Snapshot } from '../state.ts';
import { isAirline } from '../viewModel.ts';
import { formatTime } from '../wire/format.ts';
import { say } from '../wire/names.ts';
import { live } from '../wire/select.ts';
import { stationHere } from './atc.ts';
import type { StageButton } from './buttons.ts';
import { row, type StageRow } from './more.ts';
import type { StageSentence } from './sentence.ts';
import type { Page } from './values.ts';

/** The core asks what to do about it. Its other steps, and that the pilot stays off, are the time away's own (away.ts). */
const asked = (s: Snapshot) => { const a = live.away(s); return a?.unasked && a.step === 'away' && !a.quiet ? a : null; };
/** Off the network with the way back open, also where the pilot chose to stay off. */
const mayReturn = (s: Snapshot) => { const a = live.away(s); return a?.unasked && a.step === 'away' ? a : null; };
export const dropped = (s: Snapshot): boolean => !!asked(s) || (!live.away(s) && !!live.offSince(s));

/** Only where the core takes the press. */
export function reconnect(s: Snapshot, page: Page): StageButton | null {
  const flight = live.flightId(s);
  return flight && mayReturn(s) ? { press: 'net.reconnect', label: 'Reconnect', icon: 'refresh', args: { flight, press: 'back' }, disabled: page.lost } : null;
}
export function stayOff(s: Snapshot, page: Page): StageButton | null {
  const flight = live.flightId(s);
  return flight && asked(s) ? { press: 'away.stay', label: 'Stay off', icon: null, args: { flight }, disabled: page.lost } : null;
}

const ifGone = {
  files: 'If the plan is gone, wayPoint files it once.', asks: 'If there is no plan, wayPoint asks before it files one.',
  filed: 'wayPoint has filed the plan once already and does not file it again.', byHand: 'If the plan is gone, you file it yourself.',
};
/** The client is connected, but as another flight. */
export const otherConnection = (a: AwayView): string | null => (!a.observer ? null : a.noPlugin ? say(`{network} shows you as ${a.observer}, not ${a.callsign}.`) : say(`{client} is connected as ${a.observer}, not ${a.callsign}.`));
export function droppedSentence(s: Snapshot): StageSentence | null {
  if (!dropped(s)) return null;
  const a = asked(s);
  if (a?.notSaved) return { tone: 'failed', icon: 'failed', text: "wayPoint can't save the flight, so it did not connect.", second: say('You are still off {network}.') };
  // Without the client's own word it is the network's data that says so.
  if (a?.observer) return {
    tone: 'caution', icon: 'users', text: otherConnection(a)!,
    second: a.noPlugin ? 'wayPoint does not count that as this flight.' : 'wayPoint does not count that as this flight. Reconnect asks before it ends that connection.',
  };
  const who = a && stationHere(s), second = a ? who && `${who} is online where you are.` : say('Look in {client} and connect again.');
  return { tone: 'caution', icon: 'headset', text: say('You are off {network}.'), ...(second && { second }) };
}
export function droppedRows(s: Snapshot): StageRow[] {
  if (!dropped(s)) return [];
  const a = asked(s), since = a?.since ?? live.offSince(s);
  return [
    row('atc.lost', say('Off {network}'), a?.sinceUnknown || !since ? "wayPoint doesn't know since when. It was not watching." : `since ${formatTime(since)}`),
    row('atc.lost', 'Why', ["wayPoint doesn't know why the connection ended.", a?.noPlugin && a.why].filter(Boolean).join(' ')),
    ...(a ? [row('atc.lost', 'Reconnect', a.ifGone === 'first' ? say(a.noPlugin ? 'wayPoint files your flight plan again, then shows what to paste in {client}.' : 'wayPoint files your flight plan again, then connects {client}.') : a.noPlugin ? say('wayPoint checks who is online, then shows what to paste in {client}.')
      : [say('wayPoint connects {client} again and looks for your flight plan.'), a.ifGone && ifGone[a.ifGone]].filter(Boolean).join(' '))] : []),
    ...(isAirline(live.start(s)?.scenario) ? [row('atc.lost', 'Your airline', say('It may not count time off {network}.'))] : []),
  ];
}
