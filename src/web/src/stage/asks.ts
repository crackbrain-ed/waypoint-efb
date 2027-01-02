// Every ask of a flight, and the sim's: its stop on the line, the action wayPoint does for it, what it says, and its presses. The table is
// typed on every id, so a new ask fails the type check until it has a row.
import { asksAgain } from '../askPlace.ts';
import { askWorks, withoutPress } from '../dispatchRun.ts';
import { ASK } from '../oldNames.ts';
import { CHECK_AGAIN, LOOK_FOR, TRY_AGAIN } from '../phrases.ts';
import { clock } from '../startFields.ts';
import type { PlanAsk, Snapshot, StepState } from '../state.ts';
import { toolOfAsk, withRole, type Role } from '../tools.ts';
import { DISCONNECTS, isAirline, isOnline } from '../viewModel.ts';
import { formatTime, shortDate } from '../wire/format.ts';
import { calledFor, calledOf, plain, say } from '../wire/names.ts';
import type { ActivityId } from '../wire/rows.ts';
import { live } from '../wire/select.ts';
import type { ActivityMap } from './activity.ts';
import type { StageButton } from './buttons.ts';
import type { StopId } from './linePlace.ts';
import { whyUnread } from './found.ts';
import { missingNames, restLabel, withoutLabel } from './starting.ts';
import { inOrder, noteOuts, trackerAway } from './stepNote.ts';

/** `again`: it can't be taken back, so a phone asks once more. */
export interface AskPress extends StageButton { again?: true }
/** A value the pilot types or pastes elsewhere: its name, what is shown, and what is copied where that is another. Null: it is to be pressed there, not copied. */
export interface Copy { name: string; shown: string; copied: string | null }
/** How a step stands. `next`: nothing goes on there yet. */
export type Look = 'work' | 'turn' | 'failed' | 'stopped' | 'next';
export interface AskPresses { filled?: AskPress | null; ways: (AskPress | false | null | undefined)[]; copies?: Copy[] }
export interface AskCase { s: Snapshot; ask: PlanAsk; flight: string; lost: boolean; works: boolean }
export interface AskRow {
  /** Its stop; null for one that is asked after the landing. */
  stop: StopId | null;
  /** What wayPoint does for it; null where it is the pilot's alone. */
  act: ActivityId | null;
  icon: string;
  presses: (c: AskCase) => AskPresses;
  /** In place of the core's title and line, where a product is named or what is to be done depends on the flight. */
  says?: (c: AskCase) => { text: string; second?: string } | null;
}

/** What is said of a program with this job, short enough for a label; null while nobody fills it. */
export const nameFor = (role: Role): string | null => { const name = calledFor(role); return name === plain[role] ? null : name; };

const press = ({ flight, lost }: Pick<AskCase, 'flight' | 'lost'>, id: string, label: string, icon: string | null = null, args: object = {}): AskPress => ({ press: id, label, icon, args: { flight, ...args }, disabled: lost });
/** The flight whose booking the pilot makes at the airline: the core wants to hear of their return. */
export const awaitsReturn = (s: Snapshot): string | null => (live.asks(s)?.some((a) => a.back) ? live.flightId(s) ?? null : null);
export const readPress = (c: Pick<AskCase, 'flight' | 'lost'>, label = 'Read plan again') => press(c, 'dis.read', label, 'refresh');
const skip = (c: AskCase, label = 'Not this time'): AskPress => ({ ...press(c, 'dis.skip', label, 'skipped', { ask: c.ask.id }), ...(asksAgain({ type: 'skip', ask: c.ask.id }) && { again: true }) });
const done = (c: AskCase, label = 'Done'): AskPress => ({ ...press(c, 'dis.done', label, 'check', { ask: c.ask.id }), ...(asksAgain({ type: 'done', ask: c.ask.id }) && { again: true }) });
const bring = (c: AskCase, a: PlanAsk): AskPress => press(c, 'more.bring', `${a.title} myself`, 'hand', { ask: a.id });

const scenario = (s: Snapshot) => live.start(s)?.scenario;
/** The network's plugin is off: nobody sees it, and the pilot says that it is done. */
const unseen = (ask: PlanAsk) => ask.kind === 'done';
const copy = (name: string, shown: string | null | undefined, copied = shown): Copy[] => (shown && copied ? [{ name, shown, copied }] : []);

/** One booking is there, or may be: nothing names the press that makes another. */
const BOOKS: readonly string[] = ['pressed', 'booked', 'noPlanYet', 'cantTell', 'alreadyBooked', 'bookingOpen'];
/** What the airline's booking needs, in the order of its form, and the press there that comes after it where the pilot finishes what wayPoint began. */
function bookingCopies(s: Snapshot, ask: PlanAsk): Copy[] {
  const off = live.departureTime(s)?.value;
  return [
    ...copy('From', live.from(s)?.value), ...copy('To', live.to(s)?.value), ...copy('Reg', live.registration(s)?.value), ...copy('Type', live.aircraftType(s)?.value),
    ...(off ? copy('Off blocks', `${shortDate(off)} ${formatTime(off)}`, clock(off)) : []), ...copy('Network', isOnline(scenario(s)) ? nameFor('network') : 'Offline'),
    ...(ask.window === 'stopped' && !ask.mayBeBooked && !notThere({ s, ask }) && !BOOKS.includes(ask.activity?.at ?? '') ? [{ name: 'Then press', shown: 'Create Booking', copied: null }] : []),
  ];
}

// After "I've booked it" wayPoint looks for that booking: only then do these titles stand without an open press. Another look is the way on,
// so the word is not offered twice; where a booking is open there only the plan is missing, and it stays.
const saidBooked = (ask: PlanAsk): boolean =>
  !!ask.mayBeBooked && !ask.openPress && /^(Check|Looking for) your booking\b/.test(ask.title) && ask.activity?.at !== 'alreadyBooked' && !!(ask.open || ask.canRetry);

/** The core's own word for the one button that makes wayPoint book. */
const BOOK = 'Book it for me';
/**
 * Trying again only looks: after a press with its time, or after "I've booked it", told by the title. Beside an open booking alone, or once
 * the note of presses is read again, wayPoint may book.
 */
const onlyLooks = (ask: PlanAsk): boolean => (ask.openPress ? !!ask.openPress.at : !!ask.mayBeBooked && /^Check your booking\b/.test(ask.title));
/** What trying again is called: a press that may book is never called a look. */
const retryWord = (ask: PlanAsk): string => (!onlyLooks(ask) ? TRY_AGAIN : ask.until ? CHECK_AGAIN : LOOK_FOR);
/** What a look on the way back to wayPoint said, before how to book; null where there is nothing of it to say. */
function backSays({ ask }: AskCase): { text: string; second?: string } | null {
  const { looks, why, byHand, unsure } = ask.back ?? {};
  if (looks) return { text: 'Looking for your booking.' };
  const said = unsure ? "wayPoint doesn't know if your flight is booked." : why && (why === 'ready' ? say('{airline} shows no booking for this flight yet.') : why === 'none' ? say('{airline} is at another airline.') : whyUnread(why) ?? say('{airline} was not read again.'));
  if (byHand) return { text: `${ask.title}.`, second: [said, ask.line].filter(Boolean).join(' ') };
  return said ? { text: said, second: ask.line } : null;
}
/** Whether the plan that is there is this flight's; an older core asks for the press instead. */
const asksIfIts = ({ title, line }: PlanAsk): boolean => /\bIs (it|this) [^.?]+\?|\bpress Use this plan\b/.test(`${title} ${line}`);
const makePlan = (c: AskCase): AskPresses => {
  const { s, ask } = c, airline = isAirline(scenario(s)), skips = skip(c, airline && ask.window !== 'booked' ? 'Skip booking' : 'Skip the plan');
  if (c.works || live.planReadAt(s) === 'checking') return { ways: [skips] };
  // Where the core asks for the plan that is there, it is the main button; else it stands with the other ways.
  const use = ask.offers ? press(c, 'dis.usePlan', 'Use this plan', 'check', { requestId: ask.offers.requestId }) : null, told = !!use && asksIfIts(ask);
  const open = press(c, 'dis.open', ask.open ?? say(airline ? 'Open {airline}' : 'Open {planner}'), 'external', ask.open === BOOK ? { book: true } : {}),
    late = /^Booked\b/.test(ask.title) && !pluginOff(s, 'plan'), read = late ? readPress(c) : press(c, 'dis.read', airline ? "I've booked it" : "I've generated it", 'check');
  // Nothing there goes on before they are read: no way round them is offered but leaving the booking out.
  if (airline && ask.activity?.at === 'noticesFirst') return { filled: open, ways: [skips] };
  // The pilot has looked: the word that ends a press nobody can tell the end of.
  const none = airline && ask.openPress?.mayEnd ? press(c, 'dis.notBooked', 'No booking there', 'eye-off', { press: ask.openPress.at ?? null }) : null;
  const retry = airline && ask.canRetry ? press(c, 'dis.retry', retryWord(ask), 'refresh') : null, filled = told ? use : ask.open ? open : retry ?? read;
  const again = airline && saidBooked(ask) && !pluginOff(s, 'plan');
  return {
    filled, copies: airline && !late ? bookingCopies(s, ask) : [],
    ways: [
      none, ...[use, open, retry, again ? readPress(c) : read].filter((p) => p !== filled),
      !airline && ask.window === 'stopped' && press(c, 'dis.browser', 'Use my browser instead', 'external'), skips,
    ],
  };
};

/** The core's own word for the button that opens the pilot's way to file: the airline's site, or the network's form filled in. */
const MYSELF = 'File it myself';
const submitFiling = (c: AskCase): AskPresses => {
  const { s, ask } = c, filing = live.filing(s), canOpen = !!filing?.canOpen, onBooking = isAirline(scenario(s)) && filing?.onBooking !== false, skips = skip(c, 'Skip filing');
  if (!ask.window) {
    // Sent already and never to be seen: nothing here opens a page to file it once more.
    const own = canOpen && !(unseen(ask) && ask.mayBeFiled) ? press(c, 'dis.filingOpen', MYSELF, 'external') : null;
    return unseen(ask) ? { filled: done(c), ways: [own, skips] } : { filled: own, ways: [skips] };
  }
  const copies = filing?.copy?.map((v): Copy => ({ name: v.name, shown: v.value, copied: v.value })), site = press(c, 'dis.filingOpen', MYSELF, 'external', { site: true });
  if (c.works) return { ways: [skips] };
  // Nothing is to be pressed at wayPoint's own limit, or while the pilot is still connected under another callsign.
  if (ask.window === 'limited' || (ask.window === 'waiting' && !ask.open)) return { ways: [canOpen && site, skips], copies };
  return {
    filled: ask.open === MYSELF ? site : press(c, 'dis.filingOpen', ask.open ?? say('Look at {network}'), 'external'), copies,
    ways: [onBooking && canOpen && !ask.mayBeFiled && ask.open !== MYSELF && site, ask.canRetry && press(c, 'dis.filingOpen', 'Look at the form', 'external'), skips],
  };
};

/** The countdown before wayPoint disconnects. */
export const disconnectsIn = (seconds: number) => ({ text: say(`${DISCONNECTS.title} in ${seconds} s.`), second: DISCONNECTS.body });
const connect = (c: AskCase): AskPresses => {
  const { s, ask } = c, { callsign, type } = live.connect(s) ?? {};
  // While wayPoint connects only its countdown can be stopped, and another press on its way never holds that back.
  if (ask.countdown) return { ways: [{ ...press(c, 'dis.stop', 'Stop', 'stopped', { round: ask.countdown.round }), name: ask.id === 'disconnect' ? 'Stop: disconnecting' : 'Stop: connecting' }] };
  if (ask.anyway) return { filled: press(c, 'dis.connectAnyway', 'Connect anyway', 'headset'), ways: [skip(c)] };
  if (c.works) return { ways: [skip(c)] };
  // After a restart nothing is known of the connect of before: this one is as the first.
  const again = !ask.canRetry ? null : ask.activity ? press(c, 'dis.connectAgain', TRY_AGAIN, 'refresh') : press(c, 'dis.connectAgain', 'Connect now', 'headset'), seen = unseen(ask) ? done(c) : null;
  return { filled: again ?? seen, ways: [again && seen, skip(c)], copies: [...copy('Callsign', callsign), ...copy('Type', type)] };
};
function connectSays({ s, ask }: AskCase) {
  if (ask.said || ask.anyway !== undefined || ask.window) return null;
  const { callsign, type } = live.connect(s) ?? {};
  return { text: say(callsign && type ? 'Paste the callsign and the type in {client}, then press Connect.' : callsign ? 'Paste the callsign in {client}, then press Connect.' : type ? 'Paste the type in {client} with your callsign, then press Connect.' : 'Press Connect in {client}.') };
}

/** It ends wayPoint's filing of this flight, and nothing brings that back: where wayPoint would still go on by itself it asks once more. */
export const endsFiling = (p: AskPress): AskPress => (p.press === 'dis.filingOpen' && p.label === MYSELF ? { ...p, again: true } : p);

/** The same press: it does the same, or it has the same words. */
const same = (a: AskPress, b: AskPress): boolean => a.press === b.press && (a.label === b.label || JSON.stringify(a.args) === JSON.stringify(b.args));
/** What the core takes at this moment of the ways out of a step. */
const takes = ({ s, ask }: AskCase) => (p: AskPress): boolean => {
  switch (p.press) {
    case 'dis.retry': case 'dis.connectAgain': return !!ask.canRetry;
    case 'dis.notBooked': return !!ask.openPress?.mayEnd;
    case 'dis.connectAnyway': return ask.anyway === true;
    case 'dis.done': return !!ask.canDone || unseen(ask);
    case 'dis.read': return live.planReadAt(s) !== 'checking';
    case 'dis.filingRead': return !unseen(ask) && !live.active(s) && !!live.filing(s) && !live.filing(s)!.reading;
    // Filed already, or perhaps: nothing opens a page to file it once more.
    case 'dis.filingOpen': return !!live.filing(s)?.canOpen && !ask.mayBeFiled;
    default: return true;
  }
};
/** The ways on from an ask: those of its step by the core's table, in its order, then what only the ask itself knows. Where both have a press it has the ask's words. */
export function waysOut(c: AskCase, st: StepState | null, main: AskPress | null, own: AskPress[]): AskPress[] {
  const { filled, outs } = st ? noteOuts(st, { flight: c.flight, lost: c.lost, scenario: scenario(c.s), press: c.ask.openPress?.at ?? null, retry: retryWord(c.ask), takes: takes(c) }) : { filled: null, outs: inOrder<AskPress>([]) };
  const table = [filled, ...outs.on, ...outs.without, ...outs.stop].filter((p) => p !== null).map((p) => own.find((o) => same(o, p)) ?? { ...p, ...((p.press === 'dis.skip' || p.press === 'dis.done') && asksAgain({ type: p.press === 'dis.skip' ? 'skip' : 'done', ask: c.ask.id }) && { again: true as const }) });
  const all = [...table, ...own], { on, without, stop } = inOrder(all.filter((p, i) => !(main && same(main, p)) && all.findIndex((x) => same(x, p)) === i));
  return [...on, ...without, ...stop];
}

/** One that has only the pilot's word, and the asks to start a program. */
const own = (c: AskCase, leave?: string): AskPresses => {
  const { s, ask } = c, says = ask.canDone || unseen(ask) ? done(c) : null, rest = ask.inRest && live.starting(s)?.canRest ? press(c, 'dis.startRest', 'Start the rest', 'refresh') : null;
  return c.works ? { ways: [skip(c, leave)] } : { filled: says ?? rest, ways: [says && rest, skip(c, leave)] };
};
/** At the tracker: its window may be hidden, and then the pilot opens it. The way there comes first, the pilot's word that it is done beside it. */
const atTracker = (c: AskCase): AskPresses => {
  const away = trackerAway(c.s, c.ask.id);
  if (away) return { filled: noteOuts(away, c).filled, ways: [] };
  const { ask } = c, open = press(c, 'fly.openTracker', ask.open ?? say('Open {tracker}'), 'external'), says = ask.canDone || unseen(ask) ? done(c) : null;
  return c.works ? { ways: [skip(c)] } : { filled: open, ways: [says, skip(c)] };
};
const startRest = (c: AskCase): AskPresses => {
  const run = live.starting(c.s), many = (run?.missing.length ?? 0) > 1, runs = done(c, many ? 'They run already' : 'It runs already');
  const names = run ? missingNames(run) : [], on = names.length ? skip(c, withoutLabel(names)) : skip(c);
  const single = many ? (live.asks(c.s) ?? []).filter((a) => a.inRest).map((a) => bring(c, a)) : [];
  if (c.works) return { ways: [skip(c)] };
  return run?.canRest ? { filled: press(c, 'dis.startRest', restLabel(run), 'refresh'), ways: [...single, runs, on] } : { filled: runs, ways: [...single, on] };
};

const starts = (icon = 'power'): AskRow => ({ stop: 'start', act: 'act.start', icon, presses: (c) => own(c, withoutLabel([calledOf(toolOfAsk(c.ask.id, scenario(c.s)))])) });
const tracker = (stop: StopId | null, act: ActivityId): AskRow => ({ stop, act, icon: 'record', presses: atTracker });
export const askRows: Record<PlanAsk['id'], AskRow> = {
  jumpseat: { stop: 'book', act: 'act.jumpseat', icon: 'swap', presses: (c) => own(c) },
  // Its booking is the first half of it: the plan's stop has it once the flight is booked.
  makePlan: { stop: 'plan', act: 'act.plan', icon: 'route-plane', presses: makePlan, says: backSays },
  submitFiling: {
    stop: 'file', act: 'act.file', icon: 'globe', presses: submitFiling,
    says: ({ s, ask }) => (ask.window || live.filing(s)?.canOpen || (unseen(ask) && ask.mayBeFiled) ? null
      : { text: isAirline(scenario(s)) && live.filing(s)?.onBooking !== false ? say("Press Send to {network} on your booking at your airline's site.") : say('File your flight plan on {network}.') }),
  },
  // The pilot's alone: wayPoint loads nothing into the aircraft.
  loadAtOrigin: { stop: 'start', act: null, icon: 'plane', presses: (c) => own(c) },
  connect: { stop: 'connect', act: 'act.connect', icon: 'headset', presses: connect, says: connectSays },
  startRest: { stop: 'start', act: 'act.start', icon: 'power', presses: startRest },
  startMsfs: starts(), [ASK.startWeather]: starts(), [ASK.startClient]: starts(), [ASK.startTracker]: starts(),
  [ASK.refresh]: tracker('start', 'act.tracker'), [ASK.start]: tracker('start', 'act.tracker'), [ASK.complete]: tracker(null, 'act.report'),
  disconnect: { stop: null, act: 'act.disconnect', icon: 'headset', presses: (c) => (c.ask.countdown ? connect(c) : own(c)) },
};
/** The page's own ask, while no sim runs. The core knows nothing of it, so only the page puts it away. */
export const simAskRow = { stop: 'start', second: 'wayPoint keeps listening for it.', later: 'Not this time' } as const;

/** An ask at the airline until it is booked, then of the plan. */
export const rowOf = (s: Snapshot, ask: PlanAsk): AskRow =>
  (ask.id === 'makePlan' && isAirline(scenario(s)) && ask.window !== 'booked' ? { ...askRows.makePlan, stop: 'book', act: 'act.book', icon: 'ticket' } : askRows[ask.id]);

/** A plugin is off, and the step that needs it is the pilot's. */
const needs: Record<StopId, Role | null> = { book: 'airline', plan: 'planner', file: 'network', start: null, connect: 'client' };
export const pluginOff = (s: Snapshot, stop: StopId): string | null => {
  const off = live.offPlugins(s) ?? [], roles: (Role | null)[] = stop === 'connect' ? ['client', 'network'] : [needs[stop]];
  return roles.flatMap((r) => (r ? [withRole(r)] : [])).find((id) => off.includes(id)) ?? null;
};

/**
 * How it stands. wayPoint works where the ask's window says so, whatever the name of the state: one that is tried again has not failed.
 * At rest the map of the activities says what a state is.
 */
export function lookOf(s: Snapshot, ask: PlanAsk, row: ActivityMap | undefined): Exclude<Look, 'next'> {
  // A callsign that is taken, with nothing to press: wayPoint keeps looking.
  if (ask.countdown || ask.anyway === false || askWorks(ask) || (ask.id === 'makePlan' && live.planReadAt(s) === 'checking')) return 'work';
  const at = ask.activity?.at;
  if (at && row?.failed.includes(at)) return 'failed';
  if (ask.window === 'limited' || (at && row?.stopped.includes(at))) return 'stopped';
  return 'turn';
}

/** The core's line without the name of the button that stands beside it. A name that begins what is left keeps its letters. */
export function unpressed(line: string, label: string | undefined): string {
  const said = withoutPress(line, label), rest = said === line ? '' : line.slice(line.length - said.length), small = rest.slice(0, 1).toLowerCase() === said.slice(0, 1).toLowerCase() ? rest : said;
  const names = ['wayPoint', ...(Object.keys(plain) as Role[]).map((r) => calledFor(r))];
  return names.some((n) => small.startsWith(n)) ? small : said;
}

/** The states at which the core says of a plan that is not there, over where its window stands: made in the pilot's own browser, or booked by the pilot. */
const PILOTS = { plan: ['inBrowser', 'noRuntime'], book: ['yours', 'closed', 'noRuntime', 'limited'] };
/** The plan was looked for and is not there: the title says so, and the line why. At any other state the line says how that stands, and with an open press what became of it. */
export const notThere = ({ s, ask }: Pick<AskCase, 's' | 'ask'>): boolean =>
  ask.id === 'makePlan' && !!ask.stalled && (!ask.activity || (!ask.openPress && (isAirline(scenario(s)) ? !!ask.mayBeBooked && PILOTS.book.includes(ask.activity.at) : PILOTS.plan.includes(ask.activity.at))));

/** The tracker's asks in the core's own words need their title: only what it says of wayPoint's handling stands alone. */
const TITLED = /^(Your booking is ready|Press Next, then Start Flight there|Press Complete Flight, then Submit there)\.( wayPoint never sends it for you\.)?$/;
/** The refresh is what is left to do there. No state of the core tells it from the lines that ask for something else. */
const REFRESH_LEFT = /^(Your booking is ready\.$|wayPoint needs you: (open wayPoint, or press refresh|press refresh|refresh) )/;
/** What is asked, in one sentence: where wayPoint is or was at it, the core's own line says how it stands; else its title, and what to do. */
export function askSays(c: AskCase, row: AskRow, label: string | undefined): { text: string; second?: string } {
  const { ask, s } = c, own = row.says?.(c);
  if (ask.differs) return { text: ask.differs.said, second: ask.differs.then };
  if (own) return own;
  const line = unpressed(ask.line, label).replace(/^wayPoint needs you: (.)/, (_, c: string) => c.toUpperCase());
  if (notThere(c) || ask.title.endsWith('?')) return { text: /[.?]$/.test(ask.title) ? ask.title : `${ask.title}.`, second: line };
  if (ask.amber) return { text: 'Parking brake released.', second: line };
  if (ask.anyway !== undefined) return { text: `${ask.title}.`, second: line };
  if (line && !TITLED.test(ask.line) && (ask.window || ask.activity || ask.said)) return { text: line };
  return { text: `${ask.title.replace(/\.$/, '')}.`, second: line || undefined };
}

/** What the tracker does with an older booking: said only where one is open, as the pilot can act on it there. */
export const remind = ({ s, ask }: Pick<AskCase, 's' | 'ask'>): string | null =>
  (ask.id === 'makePlan' && !ask.openPress && ['bookingOpen', 'alreadyBooked'].includes(ask.activity?.at ?? '') && isAirline(scenario(s)) && live.flow(s)?.includes(withRole('tracker')) ? say('{tracker} flies your oldest open booking first.') : null);

/** Of the booking: wayPoint has no page of the airline open, so it sees none. */
const NO_PAGE: readonly string[] = ['closed', 'noRuntime', 'limited'];
const SEES = 'wayPoint will see it.', CANT_CHECK = "wayPoint can't check this.", UNSEEN = "wayPoint can't check this. Press Done when it is done.";
function refreshEnds({ line }: PlanAsk): string {
  if (!REFRESH_LEFT.test(line)) return CANT_CHECK;
  return TITLED.test(line) ? "wayPoint can't check this. Press Done when it shows." : line.includes('booking') ? 'Press Done when it shows.' : 'Press Done when your booking shows.';
}
/**
 * How what is asked ends: wayPoint sees it, or the pilot says it. Only where the core really looks (`kind`), and not beside a line that says so.
 * Null while wayPoint works, and without the core, which sees nothing then.
 */
export function closes({ s, ask, lost, works }: AskCase): string | null {
  if (lost || works || ask.countdown || ask.anyway !== undefined || ask.id === 'startRest' || trackerAway(s, ask.id)) return null;
  if (unseen(ask) && ask.amber) return CANT_CHECK;
  if (/wayPoint (sees|will see|goes on by itself|files after that|looks for your booking|reads the plan after that)/i.test(ask.line)) return null;
  // Done there is for a flight that is tracking already: one that is started now wayPoint sees.
  if (/\bpress Done\b/i.test(ask.line) && (ask.id !== ASK.start || unseen(ask))) return null;
  if (ask.id === 'jumpseat') return 'Press Done, or it closes when your booking is seen.';
  if (ask.id === 'makePlan') {
    if (!ask.window) {
      if (live.active(s) || live.planReadAt(s) === 'checking' || /once you say/.test(ask.line)) return null;
      // Only where the pilot's own word is the main button: it is what wayPoint waits for.
      if (ask.open || asksIfIts(ask)) return 'Nothing is read until you press.';
      if (!isAirline(scenario(s))) return 'wayPoint reads the plan once you say it is generated.';
      return pluginOff(s, 'plan') ? 'wayPoint goes on once you say it is booked.' : 'wayPoint reads the plan once you say it is booked.';
    }
    const at = ask.activity?.at;
    return ask.window === 'stopped' && isAirline(scenario(s)) && at && !NO_PAGE.includes(at) && !BOOKS.includes(at) && !ask.mayBeBooked ? 'wayPoint will see a booking you make.' : null;
  }
  if (unseen(ask)) return !ask.canDone ? null : ask.id === ASK.refresh ? refreshEnds(ask) : UNSEEN;
  // The network's data can't be read now, and nobody knows when it can.
  if ((ask.id === 'submitFiling' || ask.id === 'connect' || ask.id === 'disconnect') && live.networkWhy(s)) return null;
  // Once the aircraft moves the filings are not read any more. A plan that may be filed already: nothing promises that it will show.
  if (ask.id === 'submitFiling' && live.active(s)) return ask.mayBeFiled ? say("{network} doesn't show it yet.") : null;
  if (ask.id === 'submitFiling' && ask.mayBeFiled) return say("{network} doesn't show it yet. wayPoint keeps looking.");
  return ask.id === 'submitFiling' && !ask.window ? 'wayPoint will see it, about 2 min after you file it.' : SEES;
}
