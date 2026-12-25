// The online state beside the callsign. The rows are tried from the top and the first that fits wins, so every case has exactly one.
import type { Snapshot } from '../state.ts';
import { say } from '../wire/names.ts';
import { live } from '../wire/select.ts';
import { dropped } from './dropped.ts';
import type { Page } from './values.ts';

export type NetState = 'offline' | 'connecting' | 'away' | 'unknown' | 'online' | 'lost' | 'notYet';
export interface NetFacts {
  /** The flight is flown on the network. */
  onNetwork: boolean;
  /** wayPoint connects just now. */
  connecting: boolean;
  away: boolean;
  state: 'online' | 'notConnected' | 'unknown' | undefined;
  /** The connection ended in flight without wayPoint's doing. */
  dropped: boolean;
}

export function netState(f: NetFacts): NetState {
  if (!f.onNetwork) return 'offline';
  if (f.connecting) return 'connecting';
  if (f.away) return 'away';
  if (f.state === 'online') return 'online';
  if (f.state !== 'notConnected') return 'unknown';
  return f.dropped ? 'lost' : 'notYet';
}

/** With the network's name in its place. */
export const netWords: Record<NetState, string> = {
  offline: 'Offline', connecting: 'Connecting', away: 'Away', unknown: '{network}?', online: 'On {network}', lost: '{network} lost', notYet: 'Not online yet',
};
/** Shorter for a phone, where a wide callsign and wide airports leave no room for the longest one. */
export const netShort: Partial<Record<NetState, string>> = { notYet: 'Not online' };

export interface StageNet { state: NetState; text: string; short?: string; stale: boolean }
/** The step that connects is at work, by the core's own words for it: those of act.connect. */
export const CONNECTING: readonly string[] = ['counting', 'sent'];
const connects = (s: Snapshot): boolean => live.awayStep(s) === 'connecting' || CONNECTING.includes(live.askActivity(s)?.find((a) => a.ask === 'connect')?.at ?? '');
/** Steps of a time away in which the core knows the pilot connected: not gone yet, or back and looking for the plan. */
const ONLINE: readonly string[] = ['askLeave', 'leaving', 'leaveByHand', 'lookingForPlan', 'planUnread', 'planWaits', 'planChanged', 'planGone', 'planByHand', 'filing', 'filingUnknown', 'back'];
export function netOf(s: Snapshot, page: Page): StageNet {
  const on = live.flownOn(s)?.value, gone = dropped(s), step = live.awayStep(s), online = !!step && ONLINE.includes(step);
  // Once the core has seen the connection end, what the network's data still shows is of before.
  const state = netState({ onNetwork: !!on && on !== 'offline', connecting: connects(s), away: !!step && !online && !gone, state: gone ? 'notConnected' : online ? 'online' : live.online(s), dropped: gone });
  return { state, text: say(netWords[state]), ...(netShort[state] && { short: netShort[state] }), stale: page.lost };
}
