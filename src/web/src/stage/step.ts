// The step a flight is at before it moves, and every ask of it later: one sentence, the presses, how the step stands, and the small steps
// of what wayPoint does, by the core's own states. It asks nothing and counts nothing: only the time at work follows the snapshot's now.
import { askQueue, isStartAsk, type AskItem } from '../asks.ts';
import { screenStage, simAsk } from '../flightScreen.ts';
import { chainProgress, type ChainId, type ChainStep } from '../flyModel.ts';
import { UNTIL_TOLD } from '../oldNames.ts';
import { overFlight } from '../planScreen.ts';
import type { PlanAsk, Snapshot } from '../state.ts';
import { ticketShown } from '../ticket.ts';
import { isAirline, simComing } from '../viewModel.ts';
import { calledFor, nameOf, say } from '../wire/names.ts';
import type { ActivityId } from '../wire/rows.ts';
import { live } from '../wire/select.ts';
import { activityOf, type Activities, type Activity, type ActivityMap, type StepState } from './activity.ts';
import { askSays, closes, lookOf, nameFor, notThere, pluginOff, readPress, remind, rowOf, simAskRow, type AskCase, type AskPress, type Copy, type Look } from './asks.ts';
import type { StageButton } from './buttons.ts';
import { countdownOf } from './dialogs.ts';
import type { StopId } from './linePlace.ts';
import type { AppSign } from './more.ts';
import type { StageSentence, Tone } from './sentence.ts';
import { ofOne, ofRest, ofRun, throughSays } from './starting.ts';
import type { Page } from './values.ts';
import { isSlow, LONGER, workedFor } from './working.ts';

/** `words`: why an app didn't start. What the pilot has to do, and the press for it, stand once: over the line. `asks`: such a press is there. */
export interface SmallStep { name: string; state: StepState; words?: string; asks?: true; /** Of an app: its sign, and its state in its own words. */ app?: AppSign; said?: string }
export interface StageStep {
  /** What it is about: the id of an ask, or its own name. */
  key: string;
  /** Its stop; null for one that is asked later in the flight. */
  stop: StopId | null;
  act: ActivityId | null;
  look: Look;
  sentence: StageSentence | null;
  activity: Activity | null;
  /** What hangs under the stop. */
  steps: SmallStep[];
  filled: AskPress | null; quiet: AskPress | null; ways: AskPress[]; /** The way on without it, beside the button and not in the menu. */ link?: AskPress; /** It stands beside the sentence of the stage, which stays in front. */ aside?: true; copies: Copy[];
  /** What stands beside it at the same time, each with its own sentence and presses. */
  also?: StageStep[];
}

const NO_STEPS: ActivityMap = { steps: [], done: [], yours: [], failed: [], stopped: [], moves: 'nothing' };
export const TURN = 'Your turn';
/** The steps in the words of this flight, in the order of the map's. One more than the map has is what the core says at the end. */
function namesOf(s: Snapshot, act: ActivityId | null): string[] {
  const callsign = live.callsign(s)?.value ?? live.planCallsign(s), reg = live.registration(s)?.value ?? live.aircraftType(s)?.value, off = nameFor('airline');
  switch (act) {
    case 'act.book': return [say('Open {airline}'), callsign ? `Find ${callsign}` : 'Find the flight', 'Open the form', reg ? `Aircraft ${reg}` : 'Aircraft', 'Network and time', 'Check the form', off ? `Booked in ${off}` : 'Booked'];
    case 'act.plan': return [say('Fill in {planner}'), 'Generate', 'Read the plan'];
    case 'act.file': return ['Check it against the plan', 'Fill in the form', 'Send', say('{network} has it')];
    case 'act.tracker': return ['Countdown', say('Press in {tracker}')];
    case 'act.connect': { const as = live.connect(s)?.callsign ?? callsign; return ['Countdown', 'Connect', as ? `Connected as ${as}` : 'Connected']; }
    default: return [];
  }
}
/** The one step that waits, failed or stopped. The core does not say at which of its own it was, so it has the action's name. */
const turnNames: Partial<Record<string, string>> = { robotCheck: 'Show that you are human', signedOut: 'Sign in', chooseAirline: 'Choose the airline', inBrowser: 'Generate in your browser' };

/** What the core promises for a press that gets no answer. It says it only where it keeps it. */
const promise = (at: string | null, line: string): string | null => (at === 'pressed' ? /If [^.]*, wayPoint says so here\./.exec(line)?.[0] ?? null : null);
/** Of an ask without an action of wayPoint, in the words of its step. */
const ownNames: Partial<Record<PlanAsk['id'], string>> = { loadAtOrigin: 'Load the aircraft' };
const same = (a: string, b: string) => a.replace(/\.$/, '') === b.replace(/\.$/, '');

/** What is said while wayPoint is at it. A state that is none of the steps has the core's own line: it works on, and says at what. */
function working(s: Snapshot, row: ActivityMap | undefined, act: ActivityId | null, at: string | null, line: string): string {
  const { from, to } = live.start(s) ?? {}, as = live.connect(s)?.callsign ?? live.callsign(s)?.value;
  if (act === 'act.read') return say('wayPoint reads the plan from {planner}.');
  if (at === null || !act || !row?.steps.some((x) => x.at.includes(at))) return line;
  switch (act) {
    case 'act.book': return from && to ? say(`wayPoint books ${from} to ${to} in {airline}.`) : say('wayPoint books your flight in {airline}.');
    case 'act.plan': return say(at === 'pressed' ? 'Waiting for {planner}.' : at === 'reading' ? 'wayPoint reads the plan from {planner}.' : '{planner} makes the plan.');
    case 'act.file': return at === 'pressed' ? say('Sent. wayPoint checks that {network} has it.') : at === 'working' ? say('wayPoint fills in the flight plan at {network}.') : line;
    case 'act.connect': return at === 'sent' ? say(as ? `{client} connects as ${as}.` : '{client} connects.') : line;
    default: return line;
  }
}

const tones: Record<Look, Tone> = { work: 'working', turn: 'turn', failed: 'failed', stopped: 'caution', next: 'plain' };
const marks = { failed: 'failed', stopped: 'stopped', turn: 'hand' } as const;

/** The names of today's sentences are fixed ones until its page goes: here they are those of the catalogue. */
export const renamed = (text: string): string => (['planner', 'airline', 'network'] as const).reduce((t, role) => t.replaceAll(UNTIL_TOLD[role], calledFor(role)), text);

/** With the plugin off the step is the pilot's, and the way to switch it on stands with its presses. */
function offPress(s: Snapshot, stop: StopId | null, lost: boolean): AskPress[] {
  const off = stop && pluginOff(s, stop);
  return off ? [{ press: 'plg.toPlugins', label: `${nameOf(off)} is off: see Plugins`, icon: 'plug', args: { plugin: off }, disabled: lost }] : [];
}

function ofAsk(s: Snapshot, page: Page, item: AskItem & { ask: PlanAsk }, flight: string): StageStep {
  const { ask } = item, row = rowOf(s, ask), map = (act: ActivityId | null) => (act ? page.acts?.[act] : undefined), look = lookOf(s, ask, map(row.act)), works = look === 'work', c: AskCase = { s, ask, flight, lost: page.lost, works };
  const { filled = null, ways, copies = [] } = row.presses(c), rest = ways.filter((w): w is AskPress => !!w), at = ask.activity?.at ?? null;
  const checking = ask.id === 'makePlan' && live.planReadAt(s) === 'checking', booked = ask.window === 'booked', act = works && (checking || booked) ? 'act.read' : row.act;
  // The plan was asked for and did not come: that is said, and what to do about it after it. The words of a plan that is not there hold the reason themselves.
  const unread = ask.id === 'makePlan' && !works && live.planReadAt(s) === 'failed' ? live.planRead(s)?.message ?? null : null, missing = !works && notThere(c) && (!unread || ask.line.includes(unread));
  const said = askSays(c, row, filled?.label), since = ask.activity?.since, slow = works && isSlow(since, live.now(s), ask.activity?.slowAfter);
  const counts = ask.countdown && `${ask.title.replace(/\.$/, '')} in ${ask.countdown.secondsLeft} s.`, stands: Look = unread ? 'failed' : look;
  const text = counts ?? (works ? booked && !checking ? said.text : working(s, map(act), act, at, said.text) : missing ? said.text : unread ?? said.text), older = remind(c), joined = (...parts: (string | null | undefined | false)[]) => parts.filter(Boolean).join(' ') || undefined;
  const ahead = promise(at, ask.line);
  const second = counts ? ask.line.replace(/\s*Press Stop[^.]*\.$/, '') || undefined : works ? joined(slow && LONGER, ahead && !text.includes(ahead) && ahead, !slow && ask.anyway === false && said.second, older) : unread && !missing ? joined(kept(s), said.text, said.second, older, closes(c)) : joined(unread && kept(s), said.second, older, closes(c));
  // Where it stopped and only the pilot goes on, it is their turn.
  const waits = stands === 'turn' || (stands === 'stopped' && !!filled), icon = stands === 'work' ? row.icon : ask.anyway ? 'users' : marks[stands as keyof typeof marks];
  const sentence: StageSentence = {
    tone: waits ? 'turn' : tones[stands], icon, text, ...(second && { second }), ...(second && row.stop && second === closes(c) && { ends: true as const }), ...(waits && { tag: TURN }),
    ...(works && !counts && workedFor(since, live.now(s)) && { time: workedFor(since, live.now(s))! }),
  };
  // The press is made, so what is waited for is that the network has it. Only its own data says that it does.
  const seen = live.filingState(s) === 'seen' ? 'done' : at === 'pressed' ? 'work' : undefined;
  const activity = act && works ? activityOf(map(act) ?? NO_STEPS, act === 'act.read' ? 'checking' : at, act === 'act.file' ? { 'live.filingState': seen } : {}) : null;
  const names = namesOf(s, act), all = activity?.steps.length ? [...activity.steps.map((x, i): SmallStep => ({ name: names[i] ?? x.name, state: x.state })), ...names.slice(activity.steps.length).map((name): SmallStep => ({ name, state: 'toCome' }))] : [];
  const state = stands as 'turn' | 'failed' | 'stopped', does = missing ? null : act && at ? turnNames[at] ?? map(act)?.does ?? null : ask.anyway !== undefined ? map(act)?.does ?? null : null;
  // The sentence over the line is not said again: then the step has the name of what is done there.
  const title = ask.title.replace(/\.$/, ''), name = missing ? 'Read the plan' : does && !same(does, text) ? does : same(title, text) ? map(row.act)?.does ?? ownNames[ask.id] ?? title : title;
  // A countdown is stopped with a button, and beside the way to the tracker stands Done. So does the word after a look for a booking.
  const quiet = ask.countdown ? rest[0] : rest.find((w) => w.press === (filled?.press === 'fly.openTracker' ? 'dis.done' : 'dis.notBooked')) ?? null;
  return {
    key: ask.id, stop: row.stop, act, look: stands, sentence, activity: activity ?? (act ? { state, steps: [], moves: 'nothing' } : null),
    steps: works ? all : [{ name, state, ...(filled && { asks: true as const }) }],
    filled, quiet, ways: [...rest.filter((w) => w !== quiet), ...offPress(s, row.stop, page.lost)], copies,
  };
}

/** A plan that is not the flight as it was typed, or a filing that is not the plan. */
function ofDifference(s: Snapshot, page: Page, flight: string): StageStep | null {
  const over = overFlight(s), checks = live.checks(s), start = live.start(s), plan = live.plan(s);
  if (!over) return null;
  const differs = (id: string) => checks?.some((c) => c.id === id && c.state === 'differs'), stop: StopId = differs('tonights') ? 'plan' : differs('atOrigin') ? 'start' : 'file';
  const go = (press: string, label: string, icon: string, args: object = {}, disabled = false): AskPress => ({ press, label, icon, args: { flight, ...args }, disabled: page.lost || disabled });
  const mine = over.actions.map(({ what, words, disabled }): AskPress => {
    switch (what) {
      case 'useAirports': return go('dis.useAirports', words, 'route-plane', { requestId: plan!.requestId, from: start!.from, to: start!.to });
      case 'open': return go('dis.open', renamed(words), 'external');
      case 'filingRead': return go('dis.filingRead', words, 'refresh', {}, disabled);
      case 'read': return go('dis.read', words, 'refresh');
    }
  });
  const [filled = null, ...others] = mine, text = renamed(over.title);
  return {
    key: 'differs', stop, act: null, look: 'turn', activity: null, quiet: null, filled, ways: others, copies: [],
    sentence: { tone: 'turn', icon: 'mismatch', text, tag: TURN, ...(over.line && { second: renamed(over.line) }) },
    steps: [{ name: { plan: 'Check the plan', start: 'Load the aircraft', file: 'Check the flight plan' }[stop as 'plan' | 'start' | 'file'], state: 'turn', ...(filled && { asks: true as const }) }],
  };
}

/** The countdown to a press in the tracker, and that press. */
export const trackerSteps: readonly string[] = ['continue', 'refresh', 'next', 'start', 'forward'];
function ofTracker(s: Snapshot, page: Page): StageStep | null {
  const step = live.trackerStep(s), count = step && trackerSteps.includes(step) ? countdownOf(s, page.lost) : null;
  if (!count || count.press !== 'deb.leave') return null;
  const names = namesOf(s, 'act.tracker'), activity = activityOf(page.acts?.['act.tracker'] ?? NO_STEPS, 'counting')!;
  return {
    key: 'tracker', stop: 'start', act: 'act.tracker', look: 'work', activity, steps: activity.steps.map((x, i) => ({ name: names[i], state: x.state })), filled: null, copies: [],
    sentence: { tone: 'working', icon: 'record', text: count.text.replace(/([^.!?])$/, '$1.'), ...(count.second && { second: count.second }) },
    quiet: { press: count.press, label: count.label, icon: 'stopped', args: { ...count.args }, disabled: page.lost }, ways: [],
  };
}

const onTheLine: Partial<Record<ChainId, StopId>> = { book: 'book', plan: 'plan', file: 'file', start: 'start', connect: 'connect' };
/** The steps this flight has, in their order: one that does not apply is not there. */
export const stepsOf = (s: Snapshot): { stop: StopId; state: ChainStep['state'] }[] => (live.start(s) ? chainProgress(s, '').flatMap(({ id, state }) => (onTheLine[id] ? [{ stop: onTheLine[id], state }] : [])) : []);

/** Nothing is asked: the step that is at work, else the next one. */
function ofChain(s: Snapshot, page: Page, flight: string): StageStep | null {
  const all = stepsOf(s), now = all.find((x) => x.state === 'working' || x.state === 'needs') ?? all.find((x) => x.state === 'waiting') ?? all.at(-1);
  if (!now) return null;
  const step = (text: string, more: Partial<StageStep> = {}): StageStep => ({
    key: 'chain', stop: now.stop, act: null, look: 'next', activity: null, steps: [], filled: null, quiet: null, ways: offPress(s, now.stop, page.lost), copies: [], sentence: { tone: 'plain', icon: 'stage-prepare', text }, ...more,
  });
  if (live.planReadAt(s) === 'checking') return reads(s, page.acts, step('', { stop: 'plan' }));
  if (now.stop === 'start') return step(simComing(s) === 'loading' ? 'The sim is loading. Nothing for you now.' : 'No aircraft in the sim yet.');
  if (live.planReadAt(s) === 'failed' && !live.plan(s)) return notRead(s, page, flight, step('', { stop: 'plan' }));
  return step(throughSays(s) ?? 'Nothing for you now.');
}
/** The plan did not come, and the booking is made all the same. */
const kept = (s: Snapshot): string | null => (isAirline(live.start(s)?.scenario) && stepsOf(s).some((x) => x.stop === 'book' && x.state === 'done') ? 'Your booking is kept.' : null);
const reads = (s: Snapshot, acts: Activities | undefined, step: StageStep): StageStep => {
  const activity = activityOf(acts?.['act.read'] ?? NO_STEPS, 'checking')!;
  return { ...step, act: 'act.read', look: 'work', activity, steps: activity.steps, filled: null, sentence: { tone: 'working', icon: 'route-plane', text: working(s, undefined, 'act.read', null, '') } };
};
const notRead = (s: Snapshot, page: Page, flight: string, step: StageStep): StageStep => {
  const filled = readPress({ flight, lost: page.lost }), text = live.planRead(s)?.message ?? 'The plan could not be read.';
  return { ...step, act: 'act.read', look: 'failed', activity: { state: 'failed', steps: [], moves: 'nothing' }, steps: [{ name: 'Read the plan', state: 'failed', asks: true }], filled, sentence: { tone: 'failed', icon: 'failed', text, ...(kept(s) && { second: kept(s)! }) } };
};

/** The page's own ask, while no sim runs. */
const ofSim = (item: AskItem, flight: string): StageStep => {
  const { stop, icon, second, later } = simAskRow;
  return {
    key: item.id, stop, act: null, look: 'turn', activity: null, steps: [{ name: 'Start the sim', state: 'turn' }], filled: null, quiet: null, copies: [], sentence: { tone: 'turn', icon, text: `${item.title}.`, second, tag: TURN },
    ways: [{ press: 'dis.later', label: later, icon: 'skipped', args: { flight }, disabled: false }],
  };
};

const isStart = (item: AskItem): boolean => item.id === 'sim' || isStartAsk(item.id as PlanAsk['id']);
/** An ask about the apps says what is missing and what will not happen without it. */
const aboutApps = (s: Snapshot, page: Page, ask: PlanAsk, step: StageStep): StageStep => (step.look === 'work' ? step : ask.id === 'startRest' ? ofRest(s, ask, step, page.lost) : isStartAsk(ask.id) ? ofOne(s, ask, step) : step);

/** Nothing is asked: the step of Dispatch, or what became of the read of the plan. */
function unasked(s: Snapshot, page: Page, flight: string): StageStep | null {
  const none: StageStep = { key: 'plan', stop: 'plan', act: null, look: 'next', activity: null, steps: [], filled: null, quiet: null, ways: [], copies: [], sentence: null };
  if (ticketShown(s)) return ofChain(s, page, flight);
  if (live.planReadAt(s) === 'checking') return reads(s, page.acts, none);
  if (live.planReadAt(s) === 'failed') return notRead(s, page, flight, none);
  const idle = live.trackerIdle(s);
  return idle ? { ...none, key: 'idle', stop: null, look: 'turn', sentence: { tone: 'turn', icon: 'record', text: idle, tag: TURN } } : null;
}

const has = (all: readonly (AskPress | null)[], b: AskPress): boolean => all.some((x) => x?.press === b.press && JSON.stringify(x.args) === JSON.stringify(b.args));
/** The difference and the ask in one: its sentence, and every press of both once. */
const merged = (differs: StageStep, ask: StageStep): StageStep => {
  const filled = differs.filled ?? ask.filled, own = [filled, ...differs.ways];
  return { ...differs, filled, quiet: ask.quiet, ways: [...differs.ways, ...[ask.filled, ...ask.ways].filter((w): w is AskPress => !!w && !has(own, w))], copies: ask.copies, steps: differs.steps.map((x) => ({ ...x, ...(filled && { asks: true as const }) })) };
};
/** The difference without the presses that stand with the ask, and without the sentence of one that is gone: there it has another name. */
const without = (differs: StageStep, taken: readonly (AskPress | null)[]): StageStep => {
  const { sentence, ways } = differs, gone = ways.filter((w) => has(taken, w)), second = sentence?.second?.replace(/\. /g, '.\n').split('\n').filter((t) => !gone.some((w) => t.startsWith(`${w.label} `))).join(' ');
  return { ...differs, ways: ways.filter((w) => !gone.includes(w)), sentence: sentence && { ...sentence, second: second || undefined } };
};
/** Why an app didn't start stands under it only where the sentence doesn't say it. */
const once = (step: StageStep): StageStep => {
  const said = [step.sentence?.text, step.sentence?.second].join(' ');
  return step.steps.some((x) => x.words && said.includes(x.words)) ? { ...step, steps: step.steps.map(({ words, ...x }) => (words && !said.includes(words) ? { ...x, words } : x)) } : step;
};

/**
 * What is in front, and what stands beside it: the countdown in the tracker, the ask that counts down, the ask the pilot brought forward,
 * what differs, and the ask that is due. None takes the place of another: each keeps its sentence and its own presses.
 */
export function stepOf(s: Snapshot, page: Page): StageStep | null {
  const flight = live.flightId(s);
  if (!flight || live.interruption(s) || live.status(s) !== 'open') return null;
  const sim = page.later === flight ? null : simAsk(s), item = askQueue(s, sim, page.front ?? null).current, before = screenStage(s) === 'prepare';
  const asked = item ? (item.ask ? aboutApps(s, page, item.ask, ofAsk(s, page, item as AskItem & { ask: PlanAsk }, flight)) : ofSim(item, flight)) : null;
  const run = ofRun(s, page, flight, !!asked, !!item && isStart(item), !before), plain = asked || run || !before ? null : unasked(s, page, flight);
  const tracker = ofTracker(s, page), differs = before ? ofDifference(s, page, flight) : null;
  // With no press of its own the difference stands after the ask, whose presses are the way on.
  // The ask that wants the same as the difference: to load the aircraft there, or to open the plan that the difference opens too. It is said and pressed once.
  // An ask that has more to say, of a read that failed, a plan that isn't there, a booking that may be made or how its window stands, keeps its sentence and its own words on the button.
  const ask = item?.ask, bare = !!ask && !ask.window && !ask.activity && !ask.stalled && !ask.mayBeBooked && live.planReadAt(s) !== 'failed';
  const wants = differs && asked && (ask?.id === 'loadAtOrigin' ? differs.stop === 'start' : bare && asked.look === 'turn' && !!asked.filled && has(differs.ways, asked.filled)), one = wants ? merged(differs, asked) : null;
  // Else each has its own presses, and one that both have stands with the ask.
  const apart = differs && asked ? without(differs, [asked.filled, asked.quiet, ...asked.ways]) : differs;
  const last = !differs?.filled || !!item?.ask?.countdown || (!!item && item.id === page.front);
  // A run that waits for the pilot's word comes before the ask, as its press is the way on; one that goes on stands after it.
  const held = run?.look === 'turn' && !item?.ask?.countdown;
  const all = [tracker, held ? run : null, ...(one ? [one] : last ? [asked, apart] : [apart, asked]), held ? null : run].filter((x) => x !== null);
  // Nothing is asked, so only a read that failed or runs is said beside another.
  if (plain && (all.length === 0 || plain.act === 'act.read')) all.push(plain);
  const [first, ...also] = all;
  return first ? { ...once(first), ...(also.length > 0 && { also: also.map(once) }) } : null;
}

/** The step's word, large. */
export const words: Record<StopId, string> = { book: 'Booking', plan: 'Planning', file: 'Filing', start: 'Starting', connect: 'Connecting' };
/** For the press map: every press of a step, once. */
export const pressesOf = (step: StageStep | null): StageButton[] => (step ? [step, ...(step.also ?? [])].flatMap((x) => [x.filled, x.quiet, ...x.ways]).filter((p) => p !== null) : []);
