// The step a flight is at before it moves, and every ask of it later: one sentence, the presses, how the step stands, and the small steps
// of what wayPoint does, by the core's own states. It asks nothing and counts nothing: only the time at work follows the snapshot's now.
import { askQueue, doneByWayPoint, isStartAsk, type AskItem } from '../asks.ts';
import { screenStage, simAsk } from '../flightScreen.ts';
import { chainProgress, type ChainId, type ChainStep } from '../flyModel.ts';
import { UNTIL_TOLD } from '../oldNames.ts';
import { overFlight } from '../planScreen.ts';
import type { PlanAsk, Snapshot, StepState as CoreStep } from '../state.ts';
import { ticketShown } from '../ticket.ts';
import { isAirline, simComing } from '../viewModel.ts';
import { calledFor, nameOf, say } from '../wire/names.ts';
import type { ActivityId } from '../wire/rows.ts';
import { live } from '../wire/select.ts';
import { activityOf, type Activities, type Activity, type ActivityMap, type StepState } from './activity.ts';
import { kindOf, kinds, noteOf as noteOfStep, readAtText, stepOfAsk, trackerAway, twoLines, waitText } from './stepNote.ts';
import { askSays, closes, disconnectsIn, lookOf, nameFor, notThere, pluginOff, readPress, remind, rowOf, simAskRow, waysOut, endsFiling, type AskCase, type AskPress, type Copy, type Look } from './asks.ts';
import { countdownOf } from './dialogs.ts';
import type { StopId } from './linePlace.ts';
import type { AppSign } from './more.ts';
import { planGoneStep } from './planGone.ts';
import type { StageSentence } from './sentence.ts';
import { standingStep } from './standing.ts';
import { appsUnder, ofOne, ofRest, ofRun, throughSays, trackerAt } from './starting.ts';
import type { Page } from './values.ts';
import { isSlow, LONGER, workedFor } from './working.ts';

/** `words`: why an app didn't start. What the pilot has to do, and the press for it, stand once: over the line. */
export interface SmallStep { name: string; state: StepState; words?: string; /** Of an app: its sign, and its state in its own words. */ app?: AppSign; said?: string; /** What is said is seen too, where the sign does not tell it. */ seen?: true }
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
  filled: AskPress | null; /** What stops a countdown, and nothing else: it stays a button. */ quiet: AskPress | null; ways: AskPress[]; /** It went wrong or stands still: a report can be written. */ wrong?: true; /** What its stop says in place of its state: "try 3". */ stand?: string; /** It stands beside the sentence of the stage, which stays in front. */ aside?: true; copies: Copy[];
  /** What stands beside it at the same time, each with its own sentence and presses. */
  also?: StageStep[];
}

const NO_STEPS: ActivityMap = { steps: [], done: [], yours: [], failed: [], stopped: [], moves: 'nothing' };
/** The steps in the words of this flight, in the order of the map's. One more than the map has is what the core says at the end. */
function namesOf(s: Snapshot, act: ActivityId | null): string[] {
  const callsign = live.callsign(s)?.value ?? live.planCallsign(s), reg = live.registration(s)?.value ?? live.aircraftType(s)?.value, off = nameFor('airline');
  switch (act) {
    case 'act.book': return [say('Open {airline}'), callsign ? `Find ${callsign}` : 'Find the flight', 'Open the form', reg ? `Aircraft ${reg}` : 'Aircraft', 'Network and time', 'Check the form', off ? `Booked in ${off}` : 'Booked'];
    case 'act.plan': return [say('Fill in {planner}'), 'Generate', 'Read the plan'];
    case 'act.file': return ['Check it against the plan', 'Fill in the form', 'Send', say('{network} has it')];
    case 'act.connect': { const as = live.connect(s)?.callsign ?? callsign; return ['Connect', as ? `Connected as ${as}` : 'Connected']; }
    default: return [];
  }
}
/** What the core promises for a press that gets no answer. It says it only where it keeps it. */
const promise = (at: string | null, line: string): string | null => (at === 'pressed' ? /If [^.]*, wayPoint says so here\./.exec(line)?.[0] ?? null : null);

/** So long a step may stand where wayPoint has not begun it yet: after a restart it presses nothing for half a minute. */
const BEGINS_MS = 60000;
/** The ask is there a moment before wayPoint begins what it does by itself. That is no question. */
const begins = (s: Snapshot, ask: PlanAsk, st: CoreStep | null, mine: boolean): boolean =>
  mine && !ask.back && st?.why === 'notBegun' && !ask.window && !ask.activity && !ask.countdown && !ask.stalled && ask.anyway === undefined && live.planReadAt(s) !== 'failed' && Date.parse(live.now(s)) - Date.parse(st.since) < BEGINS_MS;
/** wayPoint does the step by itself, with the pilot's switches as they are. */
const byItself = (s: Snapshot, ask: PlanAsk): boolean => (ask.id === 'makePlan' ? !!(isAirline(live.start(s)?.scenario) ? live.switches(s)?.bookForMe : live.switches(s)?.makePlan) : doneByWayPoint(ask.id, live.switches(s)));

/** What is said while wayPoint is at it. A state that is none of the steps has the core's own line: it works on, and says at what. */
function working(s: Snapshot, row: ActivityMap | undefined, act: ActivityId | null, at: string | null, line: string): string {
  const { from, to } = live.start(s) ?? {}, as = live.connect(s)?.callsign ?? live.callsign(s)?.value;
  if (act === 'act.read') return say('wayPoint reads the plan from {planner}.');
  if (at === null || !act || !row?.steps.some((x) => x.at.includes(at))) return line;
  switch (act) {
    case 'act.book': return at === 'pressed' ? line : from && to ? say(`wayPoint books ${from} to ${to} in {airline}.`) : say('wayPoint books your flight in {airline}.');
    case 'act.plan': return say(at === 'pressed' ? "Waiting for {planner}'s plan." : at === 'reading' ? 'wayPoint reads the plan from {planner}.' : '{planner} generates the plan.');
    case 'act.file': return at === 'pressed' ? 'Sent. wayPoint checks that it is filed.' : at === 'working' ? 'wayPoint fills in the flight plan.' : line;
    case 'act.connect': return at === 'sent' ? say(as ? `{client} connects as ${as}.` : '{client} connects.') : line;
    default: return line;
  }
}

const NEEDS = 'wayPoint needs you: ';

/** The names of today's sentences are fixed ones until its page goes: here they are those of the catalogue. */
export const renamed = (text: string): string => (['planner', 'airline', 'network'] as const).reduce((t, role) => t.replaceAll(UNTIL_TOLD[role], calledFor(role)), text);

/** With the plugin off the step is the pilot's, and the way to switch it on stands with its presses. */
function offPress(s: Snapshot, stop: StopId | null, lost: boolean): AskPress[] {
  const off = stop && pluginOff(s, stop);
  return off ? [{ press: 'plg.toPlugins', label: `${nameOf(off)} is off: see Plugins`, icon: 'plug', args: { plugin: off }, disabled: lost }] : [];
}

function ofAsk(s: Snapshot, page: Page, item: { ask: PlanAsk }, flight: string): StageStep {
  const { ask } = item, row = rowOf(s, ask), map = (act: ActivityId | null) => (act ? page.acts?.[act] : undefined), mine = byItself(s, ask), st = stepOfAsk(s, ask.id, row.stop === 'book'), soon = begins(s, ask, st, mine), kind = st && kindOf(st), again = kind === 'again';
  const look = soon || again ? 'work' as const : lookOf(s, ask, map(row.act)), works = look === 'work', c: AskCase = { s, ask, flight, lost: page.lost, works };
  const { filled: main = null, ways, copies = [] } = row.presses(c), own = ways.filter((w): w is AskPress => !!w), quiet = ask.countdown ? own[0] : null, rest = waysOut(c, st, main, own.filter((w) => w !== quiet)), at = ask.activity?.at ?? null;
  const checking = ask.id === 'makePlan' && live.planReadAt(s) === 'checking', booked = ask.window === 'booked', act = works && (checking || booked) ? 'act.read' : row.act;
  // The plan was asked for and did not come: that is said, and what to do about it after it. The words of a plan that is not there hold the reason themselves.
  const unread = ask.id === 'makePlan' && !works && live.planReadAt(s) === 'failed' ? live.planRead(s)?.message ?? null : null, missing = !works && notThere(c) && (!unread || ask.line.includes(unread));
  // What the world has to do first is no question, and no button is filled for it.
  const waits = !works && !unread && !missing && kind === 'waits' && (ask.window === 'limited' || ask.window === 'waiting' || st?.on === 'feed' || (at === 'waiting' && !ask.line.startsWith(NEEDS))), holds = waits || soon || again, filled = holds ? null : main;
  const said = askSays(c, row, main?.label), since = ask.back?.looks ? ask.back.since : ask.activity?.since, slow = works && isSlow(since, live.now(s), ask.activity?.slowAfter);
  const off = ask.countdown && ask.id === 'disconnect' ? disconnectsIn(ask.countdown.secondsLeft) : null, counts = ask.countdown && `${ask.title.replace(/\.$/, '')} in ${ask.countdown.secondsLeft} s.`, stands: Look = unread ? 'failed' : look;
  const { text, second: more } = off ?? (counts ? { text: counts } : twoLines(works ? booked && !checking ? said.text : working(s, map(act), act, at, said.text) : missing ? said.text : unread ?? said.text)), older = remind(c), joined = (...parts: (string | null | undefined | false)[]) => parts.filter(Boolean).join(' ') || undefined;
  const ahead = promise(at, ask.line), since2 = st && kind === 'waits' && (works || waits) && !counts ? waitText(st) : undefined, read = page.lost && readAtText(live.now(s));
  const second = joined(more, off ? null : counts ? ask.line.replace(/\s*Press Stop[^.]*\.$/, '') : works ? joined(slow && LONGER, ahead && !text.includes(ahead) && !more?.includes(ahead) && ahead, !slow && ask.anyway === false && said.second, older)
    : unread && !missing ? joined(kept(s), said.text.replace(unread, '').trim(), said.second, older, closes(c)) : joined(unread && kept(s), said.second, older, closes(c)), since2, read);
  // What the tracker does next is said when it comes.
  const now = row.act === 'act.tracker' && (works || waits) && !page.lost ? second?.replace(/Then wayPoint [^.]*\.|Since [^.]*\./g, '').replace(/\s+/g, ' ').trim() || undefined : second;
  // Where it stopped and only the pilot goes on, it is their turn.
  const turn = !waits && (stands === 'turn' || (stands === 'stopped' && !!filled)), its = works || waits ? kinds.waits : turn ? kinds.needs : stands === 'failed' ? kinds.failed : { tone: 'caution' as const, icon: 'stopped' };
  // Where the core has no words for a state the step's own are said.
  const told = st && (soon || again || (turn && st.why === 'signInExpired')) ? noteOfStep(soon ? { ...st, state: 'working', why: undefined } : st, { now: live.now(s), lost: page.lost, mine }) : null;
  const drawn = !told ? null : soon ? { ...kinds.waits, text: told.text, second: joined('wayPoint does it by itself. It has not begun yet.', read) } : told;
  const sentence: StageSentence = drawn ? { ...drawn, ...(drawn.second === undefined && { second: undefined }) } : {
    ...its, ...(turn && ask.anyway && { icon: 'users' }), text, ...(now && { second: now }), ...(now && row.stop && now === closes(c) && { ends: true as const }),
    ...(works && !counts && workedFor(since, live.now(s)) && { time: workedFor(since, live.now(s))! }),
  };
  // The press is made, so what is waited for is that the network has it. Only its own data says that it does.
  const seen = live.filingState(s) === 'seen' ? 'done' : at === 'pressed' ? 'work' : undefined;
  const activity = act && works && !soon ? activityOf(map(act) ?? NO_STEPS, act === 'act.read' ? 'checking' : at, act === 'act.file' ? { 'live.filingState': seen } : {}) : null;
  const names = namesOf(s, act), all = activity?.steps.length ? [...activity.steps.map((x, i): SmallStep => ({ name: names[i] ?? x.name, state: x.state })), ...names.slice(activity.steps.length).map((name): SmallStep => ({ name, state: 'toCome' }))] : [];
  const stand = again && st?.try ? `try ${st.try}` : waits ? 'waits' : soon ? 'next' : null;
  return {
    key: ask.id, stop: row.stop, act, look: turn && stands === 'stopped' ? 'turn' : stands, sentence, activity: activity ?? (act ? { state: works ? 'work' : stands as 'turn' | 'failed' | 'stopped', steps: [], moves: 'nothing' } : null),
    steps: works && !ask.back?.looks ? all : [],
    filled, quiet, ways: [...(holds && main ? [main] : []), ...rest, ...offPress(s, row.stop, page.lost)].map((w) => (soon || st?.state === 'waiting' || again ? endsFiling(w) : w)), copies, ...((stands === 'failed' || stands === 'stopped') && !waits && { wrong: true as const }), ...(stand && { stand }),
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
    key: 'differs', stop, act: null, look: 'turn', activity: null, steps: [], quiet: null, filled, ways: others, copies: [],
    sentence: { ...kinds.needs, text, ...(over.line && { second: renamed(over.line) }) },
  };
}

/** The countdown to a press in the tracker, and that press. */
export const trackerSteps: readonly string[] = ['continue', 'refresh', 'next', 'start', 'forward'];
function ofTracker(s: Snapshot, page: Page): StageStep | null {
  const step = live.trackerStep(s), count = step && trackerSteps.includes(step) ? countdownOf(s, page.lost) : null;
  if (!count || count.press !== 'deb.leave') return null;
  return {
    key: 'tracker', stop: 'start', act: 'act.tracker', look: 'work', activity: activityOf(page.acts?.['act.tracker'] ?? NO_STEPS, 'counting'), steps: [], filled: null, copies: [],
    sentence: { ...kinds.waits, text: (step === 'refresh' ? say(`Refresh {tracker} in ${live.trackerCountdown(s)!.secondsLeft} s`) : count.text).replace(/([^.!?])$/, '$1.'), ...(count.second && { second: count.second }) },
    quiet: { press: count.press, label: 'Stop', name: say('Stop: the step in {tracker}'), icon: 'stopped', args: { ...count.args }, disabled: page.lost }, ways: [],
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
  if (now.stop === 'start') return step(simComing(s) === 'loading' ? 'MSFS is loading.' : 'No aircraft in the sim yet.');
  if (live.planReadAt(s) === 'failed' && !live.plan(s)) return notRead(s, page, flight, step('', { stop: 'plan' }));
  const through = throughSays(s);
  return through ? step(through) : { ...step(''), sentence: null };
}
/** The plan did not come, and the booking is made all the same. */
const kept = (s: Snapshot): string | null => (isAirline(live.start(s)?.scenario) && stepsOf(s).some((x) => x.stop === 'book' && x.state === 'done') ? 'Your booking is kept.' : null);
const reads = (s: Snapshot, acts: Activities | undefined, step: StageStep): StageStep => {
  const activity = activityOf(acts?.['act.read'] ?? NO_STEPS, 'checking')!;
  return { ...step, act: 'act.read', look: 'work', activity, steps: activity.steps, filled: null, sentence: { ...kinds.waits, text: working(s, undefined, 'act.read', null, '') } };
};
const notRead = (s: Snapshot, page: Page, flight: string, step: StageStep): StageStep => {
  const filled = readPress({ flight, lost: page.lost }), text = live.planRead(s)?.message ?? 'The plan was not read.';
  return { ...step, act: 'act.read', look: 'failed', activity: { state: 'failed', steps: [], moves: 'nothing' }, steps: [], filled, sentence: { ...kinds.failed, text, ...(kept(s) && { second: kept(s)! }) } };
};

/** The page's own ask, while no sim runs. */
const ofSim = (item: AskItem, flight: string): StageStep => {
  const { stop, second, later } = simAskRow;
  return {
    key: item.id, stop, act: null, look: 'turn', activity: null, steps: [], filled: null, quiet: null, copies: [], sentence: { ...kinds.needs, text: `${item.title}.`, second },
    ways: [{ press: 'dis.later', label: later, icon: 'skipped', args: { flight }, disabled: false }],
  };
};

const isStart = (item: AskItem): boolean => item.id === 'sim' || isStartAsk(item.id as PlanAsk['id']);
/** An ask about the apps says what is missing and what will not happen without it. */
const aboutApps = (s: Snapshot, page: Page, ask: PlanAsk, step: StageStep): StageStep => (step.look === 'work' ? step : ask.id === 'startRest' ? ofRest(s, ask, step) : isStartAsk(ask.id) || trackerAway(s, ask.id) ? ofOne(s, ask, step) : step);

/** Nothing is asked: the step of Dispatch, or what became of the read of the plan. */
function unasked(s: Snapshot, page: Page, flight: string): StageStep | null {
  const none: StageStep = { key: 'plan', stop: 'plan', act: null, look: 'next', activity: null, steps: [], filled: null, quiet: null, ways: [], copies: [], sentence: null };
  if (ticketShown(s)) return ofChain(s, page, flight);
  if (live.planReadAt(s) === 'checking') return reads(s, page.acts, none);
  if (live.planReadAt(s) === 'failed') return notRead(s, page, flight, none);
  const idle = live.trackerIdle(s);
  return idle ? { ...none, key: 'idle', stop: null, look: 'turn', sentence: { ...kinds.needs, ...twoLines(idle) } } : null;
}

const has = (all: readonly (AskPress | null)[], b: AskPress): boolean => all.some((x) => x?.press === b.press && JSON.stringify(x.args) === JSON.stringify(b.args));
/** The difference and the ask in one: its sentence, and every press of both once. */
const merged = (differs: StageStep, ask: StageStep): StageStep => {
  const filled = differs.filled ?? ask.filled, own = [filled, ...differs.ways], quiet = ask.quiet && !has(own, ask.quiet) ? ask.quiet : null;
  return { ...differs, filled, quiet, ways: [...differs.ways, ...[ask.filled, ...ask.ways].filter((w): w is AskPress => !!w && !has(own, w))], copies: ask.copies };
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
  // One question at a time: without a booking the filing is no use. A countdown goes on beside it, and can be stopped.
  const question = standingStep(s, page, flight) ?? planGoneStep(s, flight, page.lost);
  if (question) {
    const also = [ofTracker(s, page), ...(live.asks(s) ?? []).filter((a) => a.countdown && a.state === 'current').map((ask) => ofAsk(s, page, { ask }, flight))].filter((x) => x !== null);
    return { ...question, ...(also.length > 0 && { also }) };
  }
  const sim = page.later === flight ? null : simAsk(s), item = askQueue(s, sim, page.front ?? null).current, before = screenStage(s) === 'prepare';
  const asked = item ? (item.ask ? aboutApps(s, page, item.ask, ofAsk(s, page, item as { ask: PlanAsk }, flight)) : ofSim(item, flight)) : null;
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
  if (!first) return null;
  const own = first.stop === 'start' ? { ...first, steps: appsUnder(s, page.lost, trackerAt(s, all)) } : first;
  return { ...once(own), ...(also.length > 0 && { also: also.map(once) }) };
}

/** The step's word, large. */
export const words: Record<StopId, string> = { book: 'Booking', plan: 'Planning', file: 'Filing', start: 'Starting', connect: 'Connecting' };
