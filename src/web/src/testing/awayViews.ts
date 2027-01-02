// A time away from the network, as the page is given it at each step of the core, for the scenes and the tests. Everything in it is invented.
import type { AtcRow, AwayStretch, AwayView, Snapshot } from '../state.ts';
import { load } from './snapshots.ts';

export type Step = AwayView['step'];
export const HERE = { callsign: 'XEXC_CTR', frequency: '126.700' };
const row = (callsign: string, name: string, frequency: string, distanceNm: number | null, minutes: number | null): AtcRow => ({ callsign, name, frequency, distanceNm, minutes, atArrival: callsign.startsWith('XEXB') });
const minutesAgo = (s: Snapshot, n: number) => new Date(Date.parse(s.now) - n * 60000).toISOString();
/** Until these the pilot is still connected, from these on again. */
const ONLINE: readonly Step[] = ['askLeave', 'leaving', 'leaveByHand', 'lookingForPlan', 'planUnread', 'planWaits', 'planChanged', 'planGone', 'planByHand', 'filing', 'filingUnknown', 'back'];
const BEFORE: readonly Step[] = ['askLeave', 'leaving', 'leaveByHand'];

/** Without the warning on its route. */
function calm(s: Snapshot): Snapshot {
  s.flight!.warning = undefined;
  if (s.flight!.sector) s.flight!.sector.warnings = [];
  return s;
}
/** Control where the aircraft is, or nobody; the arrival's Approach ahead. */
export function covered(s: Snapshot, here: boolean): Snapshot {
  const toGo = (s.flight!.place as { toGoNm: number }).toGoNm, at = Math.round(toGo * 0.65 * 10) / 10, control = row(HERE.callsign, 'Example Control', HERE.frequency, null, null), approach = row('XEXB_APP', 'XEXB Approach', '124.200', at, 9.2);
  const of = (r: AtcRow | null) => ({ callsign: r?.callsign ?? null, name: r?.name ?? null, frequency: r?.frequency ?? null });
  s.flight!.atc = { state: 'ok', why: null, hereKnown: true, here: here ? [control] : [], next: [approach], nearUnplaced: [], spans: [
    { kind: here ? 'station' : 'noneSeen', fromNm: 0, toNm: at, here: true, ...of(here ? control : null) }, { kind: 'station', fromNm: at, toNm: toGo, here: false, ...of(approach) },
  ] };
  return s;
}
/** The flight at that step. `change`: what else the core says of it. */
export function at(step: Step | (string & {}), change: Partial<AwayView> = {}, { s = calm(load('vatsim-cruise')), gone = 3 }: { s?: Snapshot; gone?: number } = {}): Snapshot {
  const f = s.flight!, place = f.place as { todNm: number | null; todAbout: string | null }, online = ONLINE.includes(step as Step), left = !BEFORE.includes(step as Step), since = minutesAgo(s, gone);
  covered(s, !!change.here);
  f.away = {
    ...load('vatsim-away').flight!.away!, step: step as Step, since: left ? since : s.now, offline: left && !online, callsign: 'XAMPLE1', type: 'XTWN', fileByHand: false,
    backBy: left && !online && place.todNm !== null ? { about: place.todAbout!, by: 'topOfDescent', nm: place.todNm, mayBeEarlier: false } : null, ...change,
  };
  f.canStepAway = undefined;
  if (left) f.aways = [{ from: since, to: online ? minutesAgo(s, 0.5) : null, fromShare: 0.41, toShare: online ? 0.46 : null, sinceUnknown: false } satisfies AwayStretch];
  if (!online) Object.assign(f.network!, { state: 'notConnected', canTrack: undefined, callsign: null });
  return s;
}
/** Two minutes and a half before the top of descent. */
function soon(): Snapshot {
  const s = calm(load('vatsim-cruise')), about = new Date(Date.parse(s.now) + 150000).toISOString();
  Object.assign(s.flight!.place!, { todNm: 17.5, todMinutes: 2.5, todAbout: about });
  return at('away', {}, { s, gone: 4 });
}
/** Back for a while: only the stretch is left of it. */
function later(): Snapshot {
  const s = covered(calm(load('vatsim-descent')), true), back = Date.parse(s.flight!.stages.find((x) => x.id === 'descent')!.at!) - 60000;
  s.flight!.aways = [{ from: new Date(back - 180000).toISOString(), to: new Date(back).toISOString(), fromShare: 0.41, toShare: 0.5, sinceUnknown: false }];
  return s;
}
/** Neither the way to the descent nor who is online ahead can be told: nothing can call the pilot back. */
function untold(what: 'both' | 'descent' | 'atc' = 'both'): Snapshot {
  const s = at('away', what === 'atc' ? {} : { backBy: null }), f = s.flight!;
  if (what !== 'atc') f.place = { cantTell: 'The aircraft is more than 50 NM from the planned route.' };
  if (what !== 'descent') f.atc = { state: 'cantTell', why: 'No connection to the network.', hereKnown: false, here: [], next: [], nearUnplaced: [], spans: [] };
  return s;
}
/** An ask of the core that is open meanwhile. */
function asking(step: Step, change: Partial<AwayView> = {}): Snapshot {
  const s = at(step, change), ask = s.flight!.asks!.find((a) => a.id === 'submitFiling')!;
  Object.assign(ask, { state: 'current', closedAt: null, fact: null, canDone: true });
  return s;
}
/** A controller's call while the pilot is still, or again, connected. */
export function called(s: Snapshot): Snapshot {
  s.flight!.messages = [{ n: 1, kind: 'radio', from: HERE.callsign, frequency: HERE.frequency, at: s.now, text: 'XAMPLE1, contact me please.' }];
  return s;
}
const PLANS = { mine: 'level 23000', theirs: 'level 25000' };
type Views = Record<string, () => [Snapshot, boolean]>;
const of = (...args: Parameters<typeof at>) => (): [Snapshot, boolean] => [at(...args), false];
/** Those that look alike share a scene: leaving with checking, observer with coordinate, the plan that is not read or not attached yet with the one that is gone. */
export const awayViews = {
  leave: of('askLeave', { here: HERE }), leaveByHand: of('leaveByHand'), away: of('away'), soon: () => [soon(), false], checking: of('checking'), taken: of('taken'),
  connectedAs: of('connectedAs', { observer: 'XAMPLE9' }), coordinate: of('coordinate', { here: HERE }), cantTellAtc: of('cantTellAtc'), connecting: of('connecting'),
  connectByHand: of('connectByHand', { line: 'vPilot says it is already connected: look in vPilot.' }), lookingForPlan: of('lookingForPlan'), planChanged: of('planChanged', PLANS), planGone: of('planGone', PLANS),
  filing: of('filing', { line: 'Your turn at myVATSIM: sign in.', button: 'Look at the form' }), back: of('back', { squawk: '4521', attached: true, filed: true, here: null, online: [HERE] }),
  called: () => [called(at('planWaits')), false], untold: () => [untold(), false], asked: () => [asking('taken'), false],
  stayOff: of('away', { unasked: true, quiet: true }), stayOffOther: of('away', { unasked: true, quiet: true, observer: 'XAMPLE9' }), other: of('away', { unasked: true, observer: 'XAMPLE9', ifGone: 'files' }), later: () => [later(), false], lost: () => [at('away'), true],
} satisfies Views;
/** The steps and variants that are no scene of their own. */
export const awayOthers = {
  untoldDescent: () => [untold('descent'), false], untoldAtc: () => [untold('atc'), false], askedAway: () => [asking('away'), false], askedLeaving: () => [asking('leaving'), false], askedByHand: () => [asking('connectByHand'), false],
  stayOffOtherNoPlugin: of('away', { unasked: true, quiet: true, observer: 'XAMPLE9', noPlugin: true }),
  warned: () => [at('away', {}, { s: load('vatsim-cruise') }), false], leaveUnsure: of('askLeave'), leaveNotSaved: of('askLeave', { here: HERE, notSaved: true }), leaving: of('leaving'), stationHere: of('away', { here: HERE }), notSaved: of('away', { notSaved: true }), observer: of('observer', { observer: 'XEXA_OBS', here: HERE }),
  connectByHandAlone: of('connectByHand'), lookingByHand: of('lookingForPlan', { byHand: true }), planUnread: of('planUnread'), planWaits: of('planWaits'), planWaitsByHand: of('planWaits', { byHand: true }), planChangedByHand: of('planChanged', { ...PLANS, fileByHand: true }),
  planNever: of('planGone', { theirs: 'level 25000' }), planByHand: of('planByHand'), filingAtWork: of('filing', { line: 'wayPoint fills in the flight plan.' }), filingUnknown: of('filingUnknown'), backWithout: of('back'),
  lostAsks: of('away', { unasked: true, ifGone: 'files' }), lostNotSaved: of('away', { unasked: true, notSaved: true, ifGone: 'files' }), lostNoPlugin: of('away', { unasked: true, observer: 'XAMPLE9', noPlugin: true, why: 'Example reason.', ifGone: 'byHand' }),
  lostHere: of('away', { unasked: true, here: HERE, ifGone: 'files' }), lookingLong: of('lookingForPlan', { unasked: true, ifGone: 'files' }, { gone: 93 }),
  filingFirst: of('filingFirst', {}, { gone: 20 }), planNotFiled: of('planNotFiled', { line: "wayPoint did not file: myVATSIM didn't answer. File it on the form.", button: 'Look at the form' }, { gone: 20 }),
  planFiledLate: of('planNotFiled', { line: 'Your flight plan is filed now.', filed: true }, { gone: 24 }), lostLong: of('away', { unasked: true, ifGone: 'first' }, { gone: 20 }),
  unaskedTaken: of('taken', { unasked: true }), sinceUnknown: of('away', { unasked: true, quiet: true, sinceUnknown: true }), unknown: of('neverHeard', { line: 'Something new.' }),
} satisfies Views;
