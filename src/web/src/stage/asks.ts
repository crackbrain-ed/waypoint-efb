// Every ask of a flight, and the sim's: its stop on the line, the action wayPoint does for it, what it says, and its presses. The table is
// typed on every id, so a new ask fails the type check until it has a row. The presses go to the routes the page of today uses.
import { asksAgain } from '../askPlace.ts';
import { askWorks, withoutPress } from '../dispatchRun.ts';
import { ASK } from '../oldNames.ts';
import { clock } from '../startFields.ts';
import type { PlanAsk, Snapshot } from '../state.ts';
import { toolOfAsk, withRole, type Role } from '../tools.ts';
import { isAirline, isOnline, shortDate } from '../viewModel.ts';
import { formatTime } from '../wire/format.ts';
import { calledFor, calledOf, plain, say } from '../wire/names.ts';
import type { ActivityId } from '../wire/rows.ts';
import { live } from '../wire/select.ts';
import type { ActivityMap } from './activity.ts';
import type { StageButton } from './buttons.ts';
import type { StopId } from './linePlace.ts';
import { missingNames, restLabel, withoutLabel } from './starting.ts';

/** `again`: it can't be taken back, so a phone asks once more. */
export interface AskPress extends StageButton { again?: true }
/** A value the pilot types or pastes elsewhere: its name, what is shown, and what is copied where that is another. */
export interface Copy { name: string; shown: string; copied: string }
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
export const readPress = (c: Pick<AskCase, 'flight' | 'lost'>, label = 'Read plan again') => press(c, 'dis.read', label, 'refresh');
const skip = (c: AskCase, label = 'Not this time'): AskPress => ({ ...press(c, 'dis.skip', label, 'skipped', { ask: c.ask.id }), ...(asksAgain({ type: 'skip', ask: c.ask.id }) && { again: true }) });
const done = (c: AskCase, label = 'Done'): AskPress => ({ ...press(c, 'dis.done', label, 'check', { ask: c.ask.id }), ...(asksAgain({ type: 'done', ask: c.ask.id }) && { again: true }) });
const bring = (c: AskCase, a: PlanAsk): AskPress => press(c, 'more.bring', `${a.title} myself`, 'hand', { ask: a.id });

const scenario = (s: Snapshot) => live.start(s)?.scenario;
/** The network's plugin is off: nobody sees it, and the pilot says that it is done. */
const unseen = (ask: PlanAsk) => ask.kind === 'done';
const copy = (name: string, shown: string | null | undefined, copied = shown): Copy[] => (shown && copied ? [{ name, shown, copied }] : []);

/** What the airline's booking needs, in the order of its form. */
function bookingCopies(s: Snapshot): Copy[] {
  const off = live.departureTime(s)?.value;
  return [
    ...copy('From', live.from(s)?.value), ...copy('To', live.to(s)?.value), ...copy('Reg', live.registration(s)?.value), ...copy('Type', live.aircraftType(s)?.value),
    ...(off ? copy('Departure', `${shortDate(off)} ${formatTime(off)}`, clock(off)) : []), ...copy('Network', isOnline(scenario(s)) ? nameFor('network') : 'Offline'),
  ];
}

const makePlan = (c: AskCase): AskPresses => {
  const { s, ask } = c, airline = isAirline(scenario(s)), skips = skip(c, airline && ask.window !== 'booked' ? 'Skip booking' : 'Skip the plan');
  if (c.works || live.planReadAt(s) === 'checking') return { ways: [skips] };
  const open = press(c, 'dis.open', ask.open ?? say(airline ? 'Open {airline}' : 'Open {planner}'), 'external'), read = press(c, 'dis.read', airline ? "I've booked it" : "I've generated it", 'check');
  const retry = airline && ask.canRetry ? press(c, 'dis.retry', 'Try again', 'refresh') : null, filled = ask.open ? open : retry ?? read;
  return {
    filled, copies: airline ? bookingCopies(s) : [],
    ways: [
      ask.offers && press(c, 'dis.usePlan', 'Use this plan', 'check', { requestId: ask.offers.requestId }), ...[open, retry, read].filter((p) => p !== filled),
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

const connect = (c: AskCase): AskPresses => {
  const { s, ask } = c, { callsign, type } = live.connect(s) ?? {};
  // While wayPoint connects only its countdown can be stopped, and another press on its way never holds that back.
  if (ask.countdown) return { ways: [press(c, 'dis.stop', 'Stop the countdown', 'stopped', { round: ask.countdown.round })] };
  if (ask.anyway) return { filled: press(c, 'dis.connectAnyway', 'Connect anyway', 'headset'), ways: [skip(c)] };
  if (c.works) return { ways: [skip(c)] };
  const again = ask.canRetry ? press(c, 'dis.connectAgain', 'Try again', 'refresh') : null, seen = unseen(ask) ? done(c) : null;
  return { filled: again ?? seen, ways: [again && seen, skip(c)], copies: [...copy('Callsign', callsign), ...copy('Type', type)] };
};
function connectSays({ s, ask }: AskCase) {
  if (ask.said || ask.anyway !== undefined || ask.window) return null;
  const { callsign, type } = live.connect(s) ?? {};
  return { text: say(callsign && type ? 'Paste the callsign and the type in {client}, then press Connect.' : callsign ? 'Paste the callsign in {client}, then press Connect.' : type ? 'Paste the type in {client} with your callsign, then press Connect.' : 'Press Connect in {client}.') };
}

/** One that has only the pilot's word, and the asks to start a program. */
const own = (c: AskCase, leave?: string): AskPresses => {
  const { s, ask } = c, says = ask.canDone || unseen(ask) ? done(c) : null, rest = ask.inRest && live.starting(s)?.canRest ? press(c, 'dis.startRest', 'Start the rest', 'refresh') : null;
  return c.works ? { ways: [skip(c, leave)] } : { filled: says ?? rest, ways: [says && rest, skip(c, leave)] };
};
/** At the tracker: its window may be hidden, and only the pilot opens it. */
const atTracker = (c: AskCase): AskPresses => {
  const { ask } = c, open = ask.open || ask.amber ? press(c, 'fly.openTracker', ask.open ?? say('Open {tracker}'), 'external') : null, says = ask.canDone || unseen(ask) ? done(c) : null;
  return c.works ? { ways: [skip(c)] } : { filled: open ?? says, ways: [open && says, skip(c)] };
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
  makePlan: { stop: 'plan', act: 'act.plan', icon: 'route-plane', presses: makePlan },
  submitFiling: {
    stop: 'file', act: 'act.file', icon: 'globe', presses: submitFiling,
    says: ({ s, ask }) => (ask.window || live.filing(s)?.canOpen || (unseen(ask) && ask.mayBeFiled) ? null
      : { text: isAirline(scenario(s)) && live.filing(s)?.onBooking !== false ? say("Press Send to {network} on your booking at your airline's site.") : say('Submit the filing at {network}.') }),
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
export const simAskRow = { stop: 'start', icon: 'power', second: 'wayPoint keeps listening for it.', later: 'Not this time' } as const;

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

/** What is asked, in one sentence: where wayPoint is or was at it, the core's own line says how it stands; else its title, and what to do. */
export function askSays(c: AskCase, row: AskRow, label: string | undefined): { text: string; second?: string } {
  const { ask, s } = c, own = row.says?.(c);
  if (ask.differs) return { text: ask.differs.said, second: ask.differs.then };
  if (own) return own;
  const line = unpressed(ask.line, label);
  if (ask.amber) return { text: `Parking brake released. ${line}` };
  if (ask.anyway !== undefined) return { text: `${ask.title}.`, second: line };
  if (ask.window || ask.activity || ask.said) return { text: line };
  const remind = ask.id === 'makePlan' && isAirline(scenario(s)) && live.flow(s)?.includes(withRole('tracker')) ? say('{tracker} flies your oldest open booking first.') : null;
  return { text: `${ask.title.replace(/\.$/, '')}.`, second: [line, remind].filter(Boolean).join(' ') || undefined };
}
