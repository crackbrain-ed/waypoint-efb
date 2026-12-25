// The apps wayPoint starts for a flight, as one state: what it is at, what didn't start and why, and the way on without it. The run is the
// core's own: nothing here starts, counts or repeats anything, and what the core can't tell is said to be not known.
import { rowSays, runHalted, runSays, runShort } from '../startRun.ts';
import type { PlanAsk, Snapshot, Starting, StartingTool } from '../state.ts';
import { knownTool, roleOf, SIM, toolOfAsk, type Role } from '../tools.ts';
import { simComing } from '../viewModel.ts';
import { calledOf, say } from '../wire/names.ts';
import { live } from '../wire/select.ts';
import type { Activity, StepState } from './activity.ts';
import { waitsForStep } from './held.ts';
import { readText } from './old.ts';
import { row, type StageList, type StageRow } from './more.ts';
import type { StageSentence } from './sentence.ts';
import type { SmallStep, StageStep } from './step.ts';
import type { Page, StageValue } from './values.ts';

export type AppLook = 'notRunning' | 'running' | 'failed' | 'unknown';
/** One sign under the stop Start. `said`: its state in its own words. */
export interface StageApp { id: string; name: string; icon: string; state: AppLook; said: string }
interface App extends StageApp { step: StepState }

/** An app's own name as it was given, a tool's from the catalogue, else the plain word for its job. */
export const appName = (t: Pick<StartingTool, 'id' | 'name'>): string => t.name ?? calledOf(t.id);
const begins = (text: string) => text.slice(0, 1).toUpperCase() + text.slice(1);
/** As a sentence or a row begins: a plain word gets a capital, a name keeps its letters. */
const first = (t: Pick<StartingTool, 'id' | 'name'>): string => (t.name || knownTool(t.id) ? appName(t) : begins(appName(t)));
const list = (names: string[], word: 'and' | 'or' = 'and'): string => (names.length > 1 ? `${names.slice(0, -1).join(', ')} ${word} ${names.at(-1)}` : names[0]);

/** How far the sim itself is: its program runs before it lets wayPoint in. */
function simAt(s: Snapshot, run: Starting): 'loading' | 'notReady' | 'closed' | null {
  if (run.sim === 'closed') return 'closed';
  const at = run.tools.find((t) => t.id === SIM)?.state, coming = at === 'running' || at === 'wasRunning' ? simComing(s) : null;
  return coming === 'loading' || coming === 'notReady' ? coming : null;
}

const steps: Record<ReturnType<typeof rowSays>['status'], StepState> = { ok: 'done', starting: 'work', waiting: 'toCome', failed: 'failed', unknown: 'unknown', stopped: 'stopped' };
const looks: Partial<Record<StepState, AppLook>> = { done: 'running', failed: 'failed', unknown: 'unknown' };

/** The apps of the run in their order, each from its own state. One that ran is not said to run where the newest look didn't see it. */
function appsIn(s: Snapshot, run: Starting): App[] {
  const sim = simAt(s, run), seen = live.tools(s) ?? [];
  return run.tools.map((t, i): App => {
    const { status, words } = rowSays(run, i, sim, appName), now = seen.find((x) => x.id === t.id)?.state, own = { id: t.id, name: first(t), icon: t.id };
    const [step, said] = status === 'ok' && !t.hasOptions && now === 'notRunning' ? ['stopped' as const, 'Not running'] : status === 'ok' && !t.hasOptions && now === 'cantTell' ? ['unknown' as const, 'Not known'] : [steps[status], words];
    // It runs already, and its turn has not come: the run looks at it then.
    const look = step === 'toCome' && now === 'running' ? 'running' : looks[step] ?? 'notRunning';
    return { ...own, state: look, said: look === 'running' && step === 'toCome' ? 'Running' : said, step };
  });
}

const beside: Partial<Record<string, { said: string; state: AppLook }>> = {
  running: { said: 'Running', state: 'running' }, wasRunning: { said: 'Already running', state: 'running' }, withSim: { said: 'Starts with the sim', state: 'notRunning' },
  notRunning: { said: 'Not running', state: 'notRunning' }, cantTell: { said: 'Not known', state: 'unknown' }, planRead: { said: 'Plan read', state: 'running' }, noPlan: { said: 'No plan yet', state: 'notRunning' },
  starting: { said: 'Starting', state: 'notRunning' }, waiting: { said: 'Waiting', state: 'notRunning' }, didntStart: { said: "Didn't start", state: 'failed' },
};
const WITH_SIM: (Role | undefined)[] = ['handling', 'loading'];
/** The others of this flight: those that start with the sim by their own doing, and those wayPoint does not start. */
function othersOf(s: Snapshot): StageApp[] {
  const mine = live.starting(s)?.tools ?? [], flow = live.flow(s) ?? [];
  return (live.tools(s) ?? []).filter((t) => (flow.includes(t.id) || t.id === SIM) && !mine.some((m) => m.id === t.id)).map((t) => {
    const coming = t.id === SIM && (t.state === 'running' || t.state === 'wasRunning') ? simComing(s) : null, { said, state } = beside[t.state] ?? beside.cantTell!;
    return { id: t.id, name: first(t), icon: t.id, ...(coming === 'loading' || coming === 'notReady' ? { said: coming === 'loading' ? 'Loading, not ready yet' : 'Not ready', state: 'notRunning' as const } : { said, state }) };
  });
}

/** Without the PC a state is the last one that was read, and says so. */
export const asRead = (s: Snapshot, lost: boolean, said: string): string => { const when = lost ? readText(live.now(s), live.now(s), true) : null; return when ? `${said}, ${when}` : said; };

const signs: Record<AppLook, 'dim' | 'lit' | 'failed'> = { notRunning: 'dim', unknown: 'dim', running: 'lit', failed: 'failed' };
const rowOfApp = (a: StageApp): StageRow => ({ ...row(a.state === 'failed' ? 'dis.apps.failed' : a.id === SIM && a.state !== 'running' ? 'dis.apps.sim' : 'dis.apps.row', a.name, a.said), app: { icon: a.icon, state: signs[a.state] } });
/** Every app with its state, one press away. */
export function appRows(s: Snapshot, lost = false): StageRow[] {
  const run = live.starting(s), others = othersOf(s), withSim = others.filter((a) => WITH_SIM.includes(roleOf(a.id))), gone = run && !run.live ? loses(missingIn(run)) : null, waits = run?.held && !run.skipped ? runSays(run, live.start(s)?.scenario) : null;
  return [
    ...(waits ? [row('dis.apps.row', waits.title!, waits.line)] : []),
    ...[...(run ? appsIn(s, run) : []), ...others].map((a) => rowOfApp({ ...a, said: asRead(s, lost, a.said) })),
    ...(gone ? [row('dis.without', 'If you go on', gone)] : []),
    ...(run && withSim.length ? [row('dis.apps.row', 'Order', `In flow order. wayPoint never starts ${list(withSim.map((a) => calledOf(a.id)), 'or')}.`)] : []),
  ];
}
export const appList = (s: Snapshot, lost: boolean): StageList => ({ title: 'Apps', rows: appRows(s, lost) });

/** The signs under the stop. None while its small steps name them. */
export function appSigns(s: Snapshot, lost = false): StageApp[] {
  const run = live.starting(s);
  return run ? appsIn(s, run).map(({ step: _, ...a }) => ({ ...a, said: asRead(s, lost, a.said) })) : [];
}

/** How many run, of those that should. */
export function appsValue(s: Snapshot, page: Page): StageValue | null {
  const run = live.starting(s);
  if (!run || run.of === 0) return null;
  return { wire: 'dis.apps', label: 'Apps', figure: String(run.up), unit: `of ${run.of}`, ...(page.lost ? { state: 'stale' as const, at: live.now(s) } : { state: 'ok' as const }), more: appList(s, page.lost) };
}

/** What will not happen without it. Only what is sure whatever else is done; an app without a line here gets no sentence. */
const without = (id: string): { alone: string; short: string } | null => {
  if (id === SIM) return { alone: "Without the sim, wayPoint can't follow the flight.", short: 'no tracking' };
  switch (roleOf(id)) {
    case 'tracker': return { alone: say('Without {tracker}, no report will be sent.'), short: 'no report' };
    case 'client': return { alone: say("Without {client}, wayPoint can't connect you to {network}."), short: say('no connection to {network}') };
    default: return null;
  }
};
/** One sentence for all of them. */
function loses(all: { id: string }[]): string | null {
  const says = all.map((t) => without(t.id)).filter((x) => x !== null);
  return says.length > 1 ? `Without them: ${list(says.map((x) => x.short))}.` : says[0]?.alone ?? null;
}

const tried = ['notSeen', 'refused', 'gone', 'badOptions', 'changed', 'needsAdmin', 'noFile'];
/** What "Start the rest" would start beside a single missing one: the run goes on with those that wait. */
const others = (run: Starting) => run.tools.filter((t) => t.state === 'waiting' && !run.missing.includes(t.id));
const missingIn = (run: Starting) => run.tools.filter((t) => run.missing.includes(t.id));
/** The press starts all that is missing, so it is named for one app only where it starts that one alone. */
export function restLabel(run: Starting): string {
  const [one, more] = missingIn(run);
  if (!one || more || others(run).length || run.sim === 'notReady' || run.sim === 'closed') return 'Start the rest';
  return tried.includes(one.why ?? '') ? 'Start it again' : 'Start it';
}
export const withoutLabel = (names: string[]): string => (names.length === 1 ? `Go on without ${names[0]}` : 'Go on without them');
export const missingNames = (run: Starting): string[] => missingIn(run).map(appName);

const NAMED = 3;
/** Their names at the beginning of a sentence. */
const opens = (all: StartingTool[]) => list(all.map((t, i) => (i ? appName(t) : first(t))));
/** What is missing, by name while there are few. */
function lacks(run: Starting): string {
  const all = missingIn(run), names = all.map(appName), every = (test: (t: StartingTool) => boolean) => all.every(test);
  if (run.sim === 'notReady') return 'MSFS was not ready in time.';
  if (run.sim === 'closed') return 'MSFS closed.';
  if (every((t) => t.why === 'changed')) return `${opens(all)} changed.`;
  if (every((t) => t.state === 'cantTell')) return `Can't tell if ${list(names)} ${names.length > 1 ? 'run' : 'runs'}.`;
  if (all.some((t) => t.state === 'cantTell')) return 'Not all your apps are seen running.';
  if (names.length > NAMED) return `${names.length} of your apps are not running.`;
  if (every((t) => t.state === 'didntStart' && tried.concat('notRecorded').includes(t.why ?? ''))) return `${opens(all)} didn't start.`;
  return `${opens(all)} ${names.length > 1 ? 'are' : 'is'} not running.`;
}

/** The core's own line for it, without what the sentence says already. */
function whyOf(run: Starting, line: string): string {
  const all = missingIn(run), named = all.length <= NAMED && run.sim !== 'notReady' && run.sim !== 'closed' && !all.some((t) => t.name?.includes('. '));
  const rest = named ? line.replace(/^Still to start: .*?\.(?:\s|$)/, '') : line;
  // That they ran is said by "are not running".
  return rest.replace(/(It|They) ran before and (is|are) not running now\.\s*/, (said) => (/not running\.$/.test(lacks(run)) ? '' : said)).replace(/MSFS (was not ready in time|closed)\.\s*/, (said) => (lacks(run) === said.trim() ? '' : said))
    .replace("wayPoint can't tell if it is running, so it started nothing.", (said) => (lacks(run).startsWith("Can't tell") ? 'wayPoint started nothing.' : said)).trim();
}

/** Those that didn't start so far, while the others go on. */
function failedSoFar(run: Starting): string | null {
  const failed = missingIn(run).filter((t) => t.state === 'didntStart'), changed = failed.filter((t) => t.why === 'changed'), down = failed.filter((t) => t.why !== 'changed');
  return [down.length && `${opens(down)} didn't start.`, ...changed.map((t) => `${first(t)} changed. Answer its notice.`)].filter(Boolean).join(' ') || null;
}

/** Why one didn't start stands under it. The press is over the line, beside the sentence. */
const small = (s: Snapshot, run: Starting, lost: boolean): SmallStep[] =>
  appsIn(s, run).map((a) => ({
    name: a.name, state: a.step, said: asRead(s, lost, a.said), app: { icon: a.icon, state: signs[a.state] },
    ...(a.step === 'failed' && { words: begins(a.said.replace(/^Didn't start(: )?/, '')) || undefined }),
  })).map(({ words, ...x }) => (words ? { ...x, words: `${words}.` } : x));
const activity = (state: Activity['state']): Activity => ({ state, steps: [], moves: state === 'work' ? { dots: 'Start' } : 'nothing' });
const TURN = 'Your turn';
/** The way on without the app stands beside the button. */
const apart = (step: StageStep): Pick<StageStep, 'ways' | 'link'> => { const link = step.ways.find((w) => w.press === 'dis.skip'); return { ways: step.ways.filter((w) => w !== link), ...(link && { link }) }; };

/** The ask for what is missing: the sentence names it, the core's line says why, and what will not happen without it stands before the press. */
export function ofRest(s: Snapshot, ask: PlanAsk, step: StageStep, lost: boolean): StageStep {
  const run = live.starting(s);
  if (!run || run.missing.length === 0) return step;
  const all = missingIn(run), failed = run.sim === 'notReady' || run.sim === 'closed' || all.some((t) => t.state === 'didntStart'), alone = all.length === 1 ? all[0] : null;
  const second = [whyOf(run, ask.line), loses(all)].filter(Boolean).join(' ');
  const sentence: StageSentence = { tone: failed ? 'failed' : 'turn', icon: failed ? 'failed' : 'hand', text: lacks(run), ...(second && { second }), ...(alone && { app: alone.id }), ...(!failed && { tag: TURN }) };
  return { ...step, ...apart(step), look: failed ? 'failed' : 'turn', sentence, activity: activity(failed ? 'failed' : 'turn'), steps: small(s, run, lost) };
}

/** One app alone, which the pilot brought forward: its ask says as well what will not happen without it. */
export function ofOne(s: Snapshot, ask: PlanAsk, step: StageStep): StageStep {
  const says = loses([{ id: toolOfAsk(ask.id, live.start(s)?.scenario) }]);
  return says && step.sentence ? { ...step, sentence: { ...step.sentence, second: [step.sentence.second, says].filter(Boolean).join(' ') } } : step;
}

/**
 * The run where no ask speaks for it: held for a step the pilot left out, going on, or looking at what runs. `asked`: something else is asked.
 * Then a run that goes on without a fault is not said: the value and the signs show how far it is. `moving`: the flight has a sentence of its
 * own. Then only what the pilot can press now stands beside it, and all else is in the list of the apps.
 */
export function ofRun(s: Snapshot, page: Page, flight: string, asked: boolean, aboutApps: boolean, moving: boolean): StageStep | null {
  const run = live.starting(s);
  if (!run || waitsForStep(s) || aboutApps) return null;
  const step = (look: StageStep['look'], sentence: StageSentence, more: Partial<StageStep> = {}): StageStep => ({
    key: 'apps', stop: 'start', act: 'act.start', look, sentence, activity: look === 'next' ? null : activity(look), steps: look === 'next' ? [] : small(s, run, page.lost), filled: null, quiet: null, ways: [], copies: [], ...more,
  });
  if (run.held) {
    if (!run.skipped) return null;
    const says = runSays(run, live.start(s)?.scenario)!;
    return step('turn', { tone: 'turn', icon: 'hand', text: says.line, tag: TURN }, { filled: { press: 'dis.startAnyway', label: 'Start the apps anyway', icon: 'power', args: { flight }, disabled: page.lost }, ...(moving && { aside: true as const }) });
  }
  if (moving) return null;
  const failed = failedSoFar(run), next = run.next ?? 'the next app';
  if (run.live) {
    if (asked && !failed) return null;
    const now = run.tools.find((t) => t.state === 'starting'), text = now ? `${first(now)} is starting.` : run.sim === 'waiting' ? `Waiting for MSFS, then ${next}.` : 'Your apps are starting.';
    return step('work', { tone: 'working', icon: 'power', text, ...(now && { app: now.id }), ...(failed && { second: failed }), ...(run.of > 0 && { share: run.up / run.of }) });
  }
  if (!runHalted(run) && !runShort(run)) return null;
  // Its own notice asks about a changed file. In a critical phase the core asks nothing, and only what is so is said.
  if (run.missing.length) return asked && !failed ? null : step('next', { tone: 'plain', icon: 'power', text: failed ?? lacks(run) });
  if (asked) return null;
  // Those that wait go on by themselves with the sim. With none waiting, what ran is looked for again after a restart.
  return run.tools.some((t) => t.state === 'waiting') ? step('next', { tone: 'plain', icon: 'power', text: `Waiting for MSFS, then ${next}.` }) : step('work', { tone: 'working', icon: 'power', text: 'wayPoint checks what runs.' });
}

const ran = (t: StartingTool) => t.state === 'running' || t.state === 'wasRunning';
/** The run is through. Those the pilot closed or left out never ran and are counted beside those that run; one that ran and is gone since is not said to run. */
export function throughSays(s: Snapshot): string | null {
  const run = live.starting(s);
  if (!run || run.live || run.held || run.of === 0 || run.up < run.of || runHalted(run) || appsIn(s, run).some((a, i) => a.step !== 'done' && (ran(run.tools[i]) || (!run.closed && !run.leftOut)))) return null;
  if (!run.closed && !run.leftOut) return 'All running.';
  return `${[`${run.up} running`, run.closed && `${run.closed} closed by you`, run.leftOut && `${run.leftOut} left out`].filter(Boolean).join(', ')}.`;
}

/** The start did not come through and nobody is at it. */
export const startFailed = (s: Snapshot): boolean => { const run = live.starting(s); return !!run && !run.live && !run.held && (run.sim === 'notReady' || run.sim === 'closed' || missingIn(run).some((t) => t.state === 'didntStart')); };
