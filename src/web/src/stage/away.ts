// A time away from the network, over the stage that is there: each step of the core with its sentence, its values, its buttons, and what
// wayPoint is at as small steps under the aircraft. Every step and every press is the core's; nothing here goes on, or leaves, by itself.
import type { AwayView, Snapshot } from '../state.ts';
import { isAirline } from '../viewModel.ts';
import { durationText, formatNumber, formatTime, inAbout } from '../wire/format.ts';
import { say } from '../wire/names.ts';
import { live } from '../wire/select.ts';
import type { StepState } from './activity.ts';
import { fresh, stationHere, stationNamed } from './atc.ts';
import type { StageButton, StageButtons } from './buttons.ts';
import type { StageAsk } from './dispatch.ts';
import { otherConnection } from './dropped.ts';
import { gatesOf, milesAhead, type LineAway } from './linePlace.ts';
import { row, type StageRow } from './more.ts';
import { planTag } from './runway.ts';
import { unheard, type StageSentence } from './sentence.ts';
import type { SmallStep } from './step.ts';
import { placedNow, type Page, type StageValue } from './values.ts';

export type AwayStep = AwayView['step'];

interface Case { s: Snapshot; away: AwayView; flight: string; lost: boolean }
type Press = (c: Case) => StageButton | null;
type Says = Omit<StageSentence, 'icon'> & { icon: string };
/** `own`: the stage's, with the frequency to call first where one is given. `away`: by when to be back, and how long it has been. `back`: the squawk among the stage's own. */
type Values = 'own' | 'away' | 'back';
interface Row {
  says: (c: Case) => Says;
  values: Values;
  /** The station to agree it with leads the values. */
  call?: true;
  filled?: Press; quiet?: Press; link?: Press;
  /** The small step it stands at, and how. Left out where nothing is under way. */
  at?: [step: Name, state: StepState];
  copies?: true;
  /** Connected as this flight, so the station to call stands beside the values. */
  atc?: true;
}

// ---- The presses: each its id of the map, which sends its one value.

const press = (id: string, label: string, icon: string | null = null, more: Pick<StageButton, 'again' | 'first'> & { site?: true } = {}): Press => ({ flight, lost }) => ({
  press: id, label, icon, args: { flight, ...(more.site && { site: true }) }, disabled: lost, ...(more.again && { again: true }), ...(more.first && { first: more.first }),
});
const stay = press('away.stay', 'Stay online'), connect = press('away.connect', 'Connect now', 'headset');
/** The way out of a return: off by choice, or still off a connection that ended. */
const stop: Press = (c) => press('away.cancel', c.away.unasked ? 'Stay off' : 'Stay away')(c);
const anyway = press('away.connect', 'Connect anyway', 'headset');
const carryOn = press('away.end', 'Go on without it', null, { again: true });
const myself = press('dis.filingOpen', 'File it myself', 'external', { site: true });
const fileAgain = press('away.file', 'File it again', 'refresh', { again: true });
const connectFiled: Press = (c) => (c.away.filed ? connect(c) : filing(c) ?? anyway(c)), anywayToo: Press = (c) => (!c.away.filed && filing(c) ? anyway(c) : null);
const mine: Press = (c) => (c.away.byHand ? myself(c) : null), carryOnMine: Press = (c) => (c.away.byHand ? carryOn(c) : null);
/** What the core offers while it files: the pilot's own way, or its form. */
const filing: Press = (c) => (!c.away.button ? null : c.away.button === 'File it myself' ? myself(c) : press('dis.filingOpen', c.away.button, 'external')(c));

// ---- What is said

const TURN = 'Your turn';
const work = (text: string, second?: string): Says => ({ tone: 'working', icon: 'headset', text, ...(second && { second }) });
const turn = (icon: string, text: string, second?: string): Says => ({ tone: 'turn', icon, tag: TURN, text, ...(second && { second }) });
const caution = (icon: string, text: string, second?: string): Says => ({ tone: 'caution', icon, text, ...(second && { second }) });
const both = (...parts: (string | false | null | undefined)[]) => parts.filter(Boolean).join(' ');

const nameHere = ({ s }: Case): string | null => stationHere(s);
const airline = (s: Snapshot): string | null => (isAirline(live.start(s)?.scenario) ? say('Your airline may not count time off {network}.') : null);
const before = ({ away }: Case) => (away.seenFiled ? 'The filed plan read' : away.unasked ? 'Before the connection ended it read' : 'When you left it read');

/** After so many minutes away the network may have let go of the plan. */
const LONG = 15;
const long = ({ s, away: a }: Case) => Date.parse(live.now(s)) - Date.parse(a.since) >= LONG * 60000;
/** Under so many minutes the pilot is called back. */
const SOON = 3;
/** By when the pilot is needed, in the core's own time. Null where nothing may be counted down. */
function need(s: Snapshot, page: Page): { minutes: number; by: 'topOfDescent' | 'atc'; already: boolean } | null {
  const back = live.awayBackBy(s);
  if (!back || placedNow(s, page).state !== 'ok') return null;
  return { minutes: Math.max(0, Math.floor((Date.parse(back.about) - Date.parse(live.now(s))) / 60000)), by: back.by, already: back.nm <= 0 };
}
/** What would call the pilot back and is not known, and why. */
function unknownAhead(s: Snapshot): { atc: boolean; descent: boolean; why: string[] } {
  const seen = live.atc(s), atc = !fresh(s) || (seen !== 'ok' && seen !== 'none'), descent = typeof live.topOfDescentMinutes(s) !== 'number' && !DOWN.includes(live.stage(s) ?? '');
  return { atc, descent, why: [descent && live.notPlaced(s), atc && (live.networkWhy(s) || live.atcWhy(s))].filter((x) => typeof x === 'string' && x !== '').map((x) => (x as string).replace(/([^.])$/, '$1.')) };
}
const DOWN = ['descent', 'approach'];
function away(c: Case): Says {
  const { s, away: a, lost } = c, by = need(s, { lost }), who = nameHere(c), COME = 'Come back.';
  if (a.notSaved) return { tone: 'failed', icon: 'failed', text: "wayPoint can't save the flight, so it did not connect.", second: say('You are still off {network}.') };
  if (who) return caution('headset', `${who} is online where you are. ${COME}`);
  // Without the sim nothing can be watched, so the page does not say that it is. A silent one is told under this (sentence.ts).
  if (unheard(s)) return caution('unknown', "wayPoint doesn't know when to call you back.", live.sim(s) === 'off' ? 'Sim not connected.' : undefined);
  if (by?.already && by.by === 'topOfDescent') return caution('stage-descent', `Your aircraft has started down. ${COME}`);
  if (by && by.minutes < SOON) {
    const left = inAbout(by.minutes);
    return by.by === 'atc' ? caution('headset', `Next ATC ${left}. ${COME}`) : caution('stage-descent', `Top of descent ${left}. ${COME}`);
  }
  const no = unknownAhead(s);
  if (!by && no.atc && no.descent) return caution('unknown', "wayPoint doesn't know when to call you back.", no.why.length ? `Top of descent and next ATC: not known. ${no.why.join(' ')}` : 'Top of descent and next ATC: not known.');
  return { tone: 'plain', icon: 'coffee', text: 'You are away. wayPoint watches the flight and calls you.' };
}

// ---- The small steps. The core's word alone moves them, and each name is true however the step was passed.

type Name = 'leave' | 'gone' | 'look' | 'connect' | 'file' | 'plan';
const LEAVE: Name[] = ['leave', 'gone'], BACK: Name[] = ['look', 'connect', 'plan'], FIRST: Name[] = ['look', 'file', 'connect', 'plan'], FILES: Name[] = ['look', 'connect', 'file', 'plan'];
const names: Record<Name, string> = { leave: 'Disconnect', gone: 'Off {network}', look: 'Look who is online', connect: 'Connect', file: 'File it again', plan: 'Check the flight plan' };

/** Every step of the core. One that is not here has the core's own line. */
export const awayRows: Record<AwayStep, Row> = {
  askLeave: {
    says: (c) => {
      const who = nameHere(c), tell = who ? say('{network} asks for their permission first.') : null;
      if (c.away.notSaved) return { tone: 'failed', icon: 'failed', text: "wayPoint can't save the flight, so it did not disconnect.", second: say(who ? `Ask ${who} first. Disconnect in {client} once they agree.` : 'If a controller covers you, tell them first. Then disconnect in {client}.') };
      return who ? turn('headset', `Ask ${who} before you leave.`, both(tell, airline(c.s))) : turn('headset', "wayPoint doesn't know if a controller covers you.", both('If one does, tell them first.', airline(c.s)));
    },
    values: 'own', call: true, filled: press('away.now', 'Leave {network}', 'coffee'), link: stay, atc: true,
  },
  leaving: { says: () => work(say('Leaving {network}.')), values: 'own', at: ['leave', 'work'] },
  leaveByHand: { says: () => turn('hand', say('Disconnect in {client}.'), 'It did not disconnect by itself. wayPoint sees it when you have.'), values: 'own', link: stay, at: ['leave', 'turn'] },
  away: { says: away, values: 'away', filled: press('away.back', "I'm back", 'undo') },
  checking: { says: () => work('Looking who is online here.'), values: 'own', link: stop, at: ['look', 'work'] },
  taken: {
    says: ({ away: a }) => caution('users', `${a.callsign} is online, flown by someone else.`), values: 'away',
    // The core takes no "back" while the callsign is taken: the return is stopped first, and begun again with this press. After a connection
    // that ended by itself that stop is "Stay off", which the pilot did not choose: there it is not offered.
    filled: (c) => (c.away.unasked ? anyway(c) : press('away.back', 'Look again', 'refresh', { first: 'away.cancel' })(c)), quiet: (c) => (c.away.unasked ? null : anyway(c)), link: stop, at: ['look', 'turn'],
  },
  connectedAs: {
    says: ({ away: a }) => ({ tone: 'failed', icon: 'failed', text: say(`{client} is connected as ${a.observer ?? 'another flight'}.`), second: `Connect now ends that and connects ${a.callsign}.` }), values: 'away',
    filled: connect, link: stop, at: ['connect', 'failed'],
  },
  coordinate: {
    says: (c) => turn('headset', `Agree your return with ${nameHere(c) ?? 'the controller'} first.`, say('{network} asks for it: connect as an observer in {client} and message them.')), values: 'away', call: true,
    filled: connect, link: stop, at: ['connect', 'turn'],
  },
  observer: {
    says: (c) => turn('eye', c.away.observer ? `You are an observer as ${c.away.observer}.` : 'You are an observer.', `When ${nameHere(c) ?? 'the controller'} agrees, press Connect now. wayPoint ends the observer connection and connects your flight.`), values: 'away', call: true,
    filled: connect, link: stop, at: ['connect', 'turn'],
  },
  cantTellAtc: {
    says: () => caution('unknown', "wayPoint doesn't know who is online here.", say("Look at {client}'s controller list before you connect.")), values: 'away',
    filled: connect, link: stop, at: ['look', 'unknown'],
  },
  filingFirst: { says: ({ away: a }) => (a.line ? work('Filing your flight plan again.', a.line) : work(say('wayPoint files your flight plan again, then connects you to {network}.'))), values: 'own', link: stop, at: ['file', 'work'] },
  planNotFiled: {
    says: ({ away: a }) => turn('hand', say('You are still off {network}.'), a.line ?? undefined), values: 'away', filled: connectFiled, quiet: anywayToo, link: stop, at: ['file', 'turn'],
  },
  connecting: { says: ({ away: a }) => work(`Connecting as ${a.callsign}.`), values: 'own', link: stop, at: ['connect', 'work'] },
  connectByHand: {
    says: ({ away: a }) => turn('hand', say('Connect in {client}.'), a.line ?? 'wayPoint goes on once you are connected.'), values: 'away', link: stop, copies: true, at: ['connect', 'turn'],
  },
  lookingForPlan: { says: (c) => work('Looking for your flight plan.', c.away.ifGone === 'files' && long(c) ? 'If it is gone, wayPoint files it again in a moment.' : undefined), values: 'own', filled: mine, link: carryOnMine, at: ['plan', 'work'] },
  planUnread: { says: () => caution('unknown', "wayPoint doesn't know if your flight plan is attached.", say('No connection to {network}. wayPoint keeps looking.')), values: 'own', filled: mine, link: carryOn, at: ['plan', 'unknown'] },
  planWaits: { says: () => caution('pending', 'Your flight plan is filed, not attached yet.', 'wayPoint keeps looking.'), values: 'own', filled: mine, link: carryOn, at: ['plan', 'work'] },
  planChanged: {
    says: (c) => turn('mismatch', say('Your flight plan on {network} has changed.'), `It now reads ${c.away.mine}. ${before(c)} ${c.away.theirs}.`), values: 'own',
    filled: press('away.keep', 'Keep this plan', 'check', { again: true }), quiet: (c) => (c.away.fileByHand || c.away.byHand ? myself(c) : fileAgain(c)), at: ['plan', 'turn'],
  },
  planGone: {
    says: (c) => (c.away.mine ? turn('mismatch', say('Your flight plan is no longer on {network}.'), say(`${before(c)} ${c.away.mine}. The plan from {planner} says ${c.away.theirs}.`))
      : turn('mismatch', say('No flight plan of yours is on {network}.'), say(`The plan from {planner} says ${c.away.theirs}. wayPoint files it once.`))),
    values: 'own', filled: fileAgain, quiet: myself, link: carryOn, at: ['plan', 'turn'],
  },
  planByHand: { says: () => turn('mismatch', say('Your flight plan is no longer on {network}.'), 'wayPoint does not file this one. It will see yours.'), values: 'own', filled: myself, link: carryOn, at: ['plan', 'turn'] },
  // With a button it waits for the pilot, and the core's line says for what.
  filing: {
    says: ({ away: a }) => (a.button ? turn('hand', 'Filing your flight plan again.', a.line ?? undefined) : work('Filing your flight plan again.', a.line ?? undefined)), values: 'own',
    filled: filing, link: (c) => (c.away.button ? carryOn(c) : null), at: ['file', 'work'],
  },
  filingUnknown: {
    says: () => caution('unknown', "wayPoint doesn't know if the plan was filed.", say("{network} doesn't show it yet. wayPoint keeps looking.")), values: 'own',
    filled: press('dis.filingOpen', 'Look at {network}', 'external'), link: carryOn, at: ['file', 'unknown'],
  },
  back: {
    says: ({ away: a }) => ({ tone: 'plain', icon: 'headset', text: a.attached ? say('Back on {network}, plan attached. Check your squawk.') : say('Back on {network}. Check your squawk.'), ...(a.filed && { second: 'wayPoint filed your flight plan again.' }) }),
    values: 'back', at: ['plan', 'done'], atc: true,
  },
};
/** The pilot stays off by choice: one line, and the way back. That the client is connected as another flight comes first. */
const quietOff: Row = {
  says: ({ away: a }) => (a.observer ? caution('users', otherConnection(a)!, 'You chose to stay off.') : { tone: 'plain', icon: 'headset', text: a.sinceUnknown ? say('Off {network}. You chose to stay off.') : say(`Off {network} since ${formatTime(a.since)}. You chose to stay off.`) }),
  values: 'own', quiet: press('away.back', 'Reconnect', 'refresh'),
};
/** A step this page does not know: what the core says of it. */
const unknown: Row = { says: ({ away: a }) => ({ tone: 'plain', icon: 'headset', text: a.line ?? say('You are off {network}.') }), values: 'own' };

/** Its row; null without one, and where the connection ended by itself and the pilot is asked: that is dropped.ts. */
function rowOf(a: AwayView | null | undefined): Row | null {
  if (!a || (a.unasked && a.step === 'away' && !a.quiet)) return null;
  return a.step === 'away' && a.quiet ? quietOff : Object.hasOwn(awayRows, a.step) ? awayRows[a.step] : unknown;
}

/** Every step up to where it stands is behind it. The plan is only checked once the core says that the pilot is back with it. */
function stepsOf({ away: a }: Case, { at }: Row): SmallStep[] {
  if (!at) return [];
  const first = a.step === 'filingFirst' || a.step === 'planNotFiled', [name, state] = first && a.filed ? (['connect', 'turn'] as const) : at, list = LEAVE.includes(name) ? LEAVE : first ? FIRST : name === 'file' || a.filed ? FILES : BACK, here = list.indexOf(name);
  if (a.step === 'back' && !a.attached) return [];
  const asks = a.step === 'filing' && !!a.button;
  return list.map((n, i) => ({ name: say(names[n]), state: i < here ? 'done' : i > here ? 'toCome' : asks ? 'turn' : state }));
}

// ---- The values

const value = (wire: string, label: string, figure: string, unit: string | undefined, rows: StageRow[], more: Partial<StageValue> = {}): StageValue =>
  ({ wire, label, figure, ...(unit && { unit }), state: 'ok', more: { title: label, rows }, ...more }) as StageValue;

/** By when to be back: an estimate, at the speed of now. */
function needValue(s: Snapshot, page: Page): StageValue | null {
  const by = need(s, page);
  if (!by) return null;
  const rows = needRows(s, page);
  if (by.already) return value('away.need', 'Be back', 'now', undefined, rows);
  if (by.minutes < 1) return value('away.need', 'Be back in', 'under 1', 'min', rows);
  const text = `about ${durationText(by.minutes * 60000)}`;
  return value('away.need', 'Be back in', text.slice(0, -' min'.length), 'min', rows);
}
function needRows(s: Snapshot, page: Page): StageRow[] {
  const back = live.awayBackBy(s), by = need(s, page);
  if (!back || !by) return [];
  return [
    row('away.need', 'Be back', by.already ? 'now' : `about ${formatTime(back.about)}, ${by.by === 'atc' ? 'at the next ATC' : 'at the top of descent'}`),
    ...(back.mayBeEarlier ? [row('away.need', 'It can be earlier', 'Not all of the ATC before it is known.')] : []),
  ];
}
function descentValue(s: Snapshot, page: Page, here: number): StageValue | null {
  const gate = gatesOf(s, page.lost, here).find((g) => g.id === 'tod');
  if (!gate?.at || gate.state === 'done' || gate.state === 'missed' || page.lost) return null;
  const at = formatTime(gate.at).slice(0, -1), plan = gate.kind === 'plan', tag = plan && planTag('plan', 'air.tod');
  return value('air.tod', 'Top of descent', plan ? at : `about ${at}`, 'Z', [], { ...(tag && { tag }), ...(!plan && placedNow(s, page)) });
}
/** The next station that is online now, likely in so long. */
function nextValue(s: Snapshot, page: Page): StageValue | null {
  const next = live.atcNext(s)?.[0];
  if (!next || page.lost || !fresh(s) || placedNow(s, page).state !== 'ok' || live.awayBackBy(s)?.nm === 0) return null;
  const rows = [row('away.natc', next.name ?? next.callsign, next.frequency)];
  if (next.minutes !== null) return value('away.natc', 'Next ATC in', next.minutes < 1 ? 'under 1' : `about ${Math.floor(next.minutes)}`, 'min', rows);
  return next.distanceNm === null ? null : value('away.natc', 'Next ATC in', `about ${formatNumber(next.distanceNm)}`, 'NM', rows);
}
/** "0:34". Nobody knows it where the connection ended unseen. */
function goneValue(s: Snapshot, page: Page): StageValue | null {
  const since = live.awaySince(s);
  if (!since || live.awaySinceUnknown(s) || page.lost) return null;
  const minutes = Math.max(0, Math.floor((Date.parse(live.now(s)) - Date.parse(since)) / 60000));
  return value('away.gone', 'Away for', `${Math.floor(minutes / 60)}:${String(minutes % 60).padStart(2, '0')}`, undefined, []);
}
export function squawkValue(s: Snapshot): StageValue {
  const code = live.awaySquawk(s), more = { title: 'Squawk', rows: [] as StageRow[] };
  return code ? { ...value('away.squawk', 'Squawk', code, undefined, []), code: true, under: { wire: 'away.squawk', text: 'as last assigned' } } as StageValue
    : { wire: 'away.squawk', label: 'Squawk', figure: null, state: 'sign', sign: 'ask ATC', more };
}

function valuesOf(c: Case, page: Page, { values, call }: Row, own: (StageValue | null)[], here: number): (StageValue | null)[] {
  const { s, away: { here: station } } = c, mine = own.filter((v) => v !== null), has = (wire: string) => mine.find((v) => v.wire === wire) ?? null;
  const leads = call && station ? value('atc.here', 'Contact on', station.frequency, undefined, [row('atc.here', nameHere(c)!, station.frequency)], { code: true }) : null;
  const rest = leads ? mine.filter((v) => v.wire !== 'air.fuel') : mine;
  if (values === 'back') return [rest[0] ?? null, squawkValue(s), ...rest.slice(1).filter((v) => v.wire !== 'air.fuel')];
  if (values === 'own') return [leads, ...rest];
  // In the air the pilot needs the level and the speed beside when to be back. On the ground the stage has its own.
  const flying = has('air.level') ? [has('air.level'), has('air.ias'), goneValue(s, page), has('air.wind')] : [...rest, goneValue(s, page)];
  return [leads, leads ? null : needValue(s, page), descentValue(s, page, here), nextValue(s, page), ...flying];
}

// ---- What goes over the stage

export interface OverStage {
  sentence: StageSentence;
  buttons: StageButtons;
  values: (own: (StageValue | null)[]) => (StageValue | null)[];
  rows: StageRow[];
  step: StageAsk;
  /** The station to call has its place beside the values. */
  atc: boolean;
}

/** The client is connected, as this flight or as another callsign such as an observer: a controller's message can be answered. */
export function canAnswer(s: Snapshot): boolean {
  const a = live.away(s);
  return !!a && (!a.offline || !!a.observer || ['observer', 'coordinate', 'connectedAs'].includes(a.step));
}

/** Null without a time away that has something of its own to say. `here`: where the aircraft is on the line. */
export function awayOf(s: Snapshot, page: Page, here: number): OverStage | null {
  const a = live.away(s), flight = live.flightId(s), r = rowOf(a);
  if (!a || !flight || !r) return null;
  const c: Case = { s, away: a, flight, lost: page.lost }, steps = stepsOf(c, r), work = steps.some((x) => x.state === 'work') && !page.lost, { icon, ...said } = r.says(c), named = (b: StageButton | null | undefined) => (b ? { ...b, label: say(b.label) } : null);
  const air = airline(s), online = live.awayOnline(s), off = !['askLeave', 'leaving', 'leaveByHand', 'back'].includes(a.step);
  return {
    sentence: { ...said, icon }, atc: !!r.atc && !(r.call && a.here), values: (own) => valuesOf(c, page, r, own, here),
    buttons: { filled: named(r.filled?.(c)), quiet: named(r.quiet?.(c)), link: named(r.link?.(c)) },
    rows: [
      ...(a.step === 'back' ? [row('away.step', 'Online here', !online ? 'not known' : online.length === 0 ? 'No ATC online' : online.map((x) => `${stationNamed(s, x.callsign)} ${x.frequency}`).join(', '))] : []),
      ...needRows(s, page), ...(a.step === 'away' && !a.quiet && unknownAhead(s).descent ? [row('air.tod', 'Top of descent', both('distance not known.', live.notPlaced(s)))] : []), ...(off ? [row('away.gone', say('Off {network}'), a.sinceUnknown ? "wayPoint doesn't know since when. It was not watching." : `since ${formatTime(a.since)}`)] : []),
      ...(air ? [row('away.step', 'Your airline', say('It may not count time off {network}.'))] : []),
    ],
    step: {
      act: steps.length ? (a.step === 'leaving' || a.step === 'leaveByHand' ? 'act.leave' : 'act.back') : null, under: 'aircraft', steps, work, moves: work ? { kind: 'ask', from: here, to: here, doneAt: null } : null,
      ways: [], wrong: false, copies: r.copies ? [{ name: 'Callsign', shown: a.callsign, copied: a.callsign }, ...(a.type ? [{ name: 'Type', shown: a.type, copied: a.type }] : [])] : [],
    },
  };
}

/** Where on the line the pilot has to be back. Already needed, not known, a connection that ended, or off by the pilot's own choice: no mark. */
export function awayMark(s: Snapshot, page: Page, here: number): LineAway | null {
  const back = live.awayBackBy(s), by = need(s, page), place = milesAhead(s, here);
  return back && by && place && !by.already && live.awayStep(s) && !live.away(s)?.quiet && !live.away(s)?.unasked ? { at: place(back.nm), label: 'be back here', soon: by.minutes < SOON } : null;
}
