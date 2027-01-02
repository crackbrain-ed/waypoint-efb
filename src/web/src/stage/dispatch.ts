// The flight before it moves: the word of the step, its sentence and presses, and the small steps under its stop. While something is asked
// later in the flight the same goes over the drawing of that stage. Everything is the core's own state; nothing here goes on by itself.
import type { Snapshot } from '../state.ts';
import { live } from '../wire/select.ts';
import { calledFor } from '../wire/names.ts';
import { heldWords } from '../startRun.ts';
import { isOnline } from '../viewModel.ts';
import { endingOf } from './dialogs.ts';
import { ofPlan } from './more.ts';
import { pluginOff, type AskPress, type Copy } from './asks.ts';
import { ENDS, readAgain, beforeOf, offBlocks, passedOn, sourceOf, stopAt, typeOf, type Before } from './before.ts';
import { drawingOf } from './drawing.ts';
import type { StopId } from './linePlace.ts';
import type { StageDrawing } from './model.ts';
import { row, type StageList, type StageRow } from './more.ts';
import { planTag } from './runway.ts';
import { asUrgent, mostUrgent, withPause, type StageSentence } from './sentence.ts';
import { appSigns, appsValue } from './starting.ts';
import { stepOf, stepsOf, words, type SmallStep, type StageStep } from './step.ts';
import type { Page, StageValue } from './values.ts';

/** One of several that stand at once: its sentence, and the presses that answer it. */
export interface StageQuestion { key: string; sentence: StageSentence; filled: AskPress | null; quiet: AskPress | null; /** Several that weigh the same: buttons under the words. */ answers?: AskPress[]; ways: AskPress[]; copies: Copy[]; wrong: boolean; /** A step of Dispatch: its button stands at the right edge. */ edge?: true }

/** What the page draws of a step beside its sentence. */
export interface StageAsk {
  /** The row of the map its steps are of; null where the step is the pilot's alone. */
  act: string | null;
  /** The stop the steps hang under. None: they hang under the aircraft. */
  under: StopId | 'aircraft';
  steps: SmallStep[];
  work: boolean;
  /** The pilot has to answer it. */
  asks?: boolean;
  /** What moves on the line, by places along it. */
  moves: { kind: 'run' | 'ask'; from: number; to: number; doneAt: number | null } | null;
  /** The presses without a button of their own, and the values for a form. */
  ways: AskPress[];
  answers?: AskPress[];
  copies: Copy[];
  /** It went wrong: a report can be written. */
  wrong: boolean;
  edge?: true;
  /** What it is called among several. */
  key?: string;
  /** Where more than one stands at once: all of them, the first in front. Their presses are here and nowhere else. */
  questions?: StageQuestion[];
}

/** How much of the way between the airports is planned: a third with each step of the plan, all of it with the plan. */
export function routeOf(s: Snapshot, step: StageStep | null): number | null {
  if (live.plan(s)) return 1;
  if (step?.act !== 'act.plan' || step.look !== 'work') return null;
  const at = step.steps.findIndex((x) => x.state === 'work');
  // It is whole only once the plan is there.
  return at < 0 ? null : Math.min(at + 1, step.steps.length - 1) / step.steps.length;
}

/** Dots run to a stop from the one before it, rings leave the stop. In the air they leave the aircraft. */
function movesOf(step: StageStep, page: Page, last: number | null, here: number): StageAsk['moves'] {
  if (step.look !== 'work' || page.lost || !step.act) return null;
  const to = here < 0 && step.stop ? stopAt[step.stop] : here, how = page.acts?.[step.act]?.moves, waits = step.act === 'act.file' && step.steps.at(-1)?.state === 'work';
  if (here >= 0 || waits || (typeof how === 'object' && 'rings' in how)) return { kind: 'ask', from: to, to, doneAt: here < 0 ? last : null };
  return { kind: 'run', from: here, to, doneAt: last };
}

const asked = (step: StageStep, page: Page, last: number | null, here: number): StageAsk => ({
  // Later in the flight the apps are a list in More, not steps under the aircraft.
  act: step.act, under: here < 0 && step.stop ? step.stop : 'aircraft', steps: here < 0 && step.stop ? step.steps : step.look === 'work' && step.stop !== 'start' ? step.steps : [], work: step.look === 'work' && !page.lost, asks: step.look !== 'work' && step.look !== 'next',
  moves: movesOf(step, page, last, here), ways: step.ways, copies: step.copies, wrong: !!step.wrong || step.look === 'failed',
});

const BEFORE: Record<StopId, [number, number]> = { book: [-11.75, -1], plan: [-11.75, -1], file: [-9.6, -1.6], start: [-9, 1.4], connect: [-7, 2.2] };
/** The last stop that is behind the step: where the aircraft is while wayPoint is on its way to the next. */
const lastDone = (b: Before, stop: StopId): number | null => b.nodes.filter((n) => n.at < stopAt[stop] && (n.state === 'done' || n.state === 'skipped')).at(-1)?.at ?? null;

/** What becomes of the flight plan on the network this flight is flown on. */
function files(s: Snapshot, on: boolean): string {
  const at = live.filingState(s), done = stepsOf(s).find((x) => x.stop === 'file')?.state;
  if (!on || at === 'skipped' || done === 'off') return 'Nothing is filed';
  return at === 'seen' ? 'Filed' : pluginOff(s, 'file') ? 'You file it yourself' : 'The plan will be filed';
}

function valuesOf(s: Snapshot, page: Page, stop: StopId): StageValue[] {
  const off = offBlocks(s), type = typeOf(s), reg = live.registration(s)?.value, net = live.flownOn(s)?.value, on = !!net && net !== 'offline', name = calledFor('network'), z = off && /^(.*\d)Z$/.exec(off.at);
  const tag = planTag('plan', 'dis.dep'), good = page.lost ? { state: 'stale', at: live.now(s) } : { state: 'ok' };
  // At their stop the count of the apps stands in place of the network, which the head has too. At the others the stop and the signs under it have it.
  const apps = stop === 'start' ? appsValue(s, page) : null;
  const value = (wire: string, label: string, figure: string, rows: StageRow[], more: Partial<StageValue> = {}): StageValue => ({ wire, label, figure, ...good, more: { title: label, rows }, ...more } as StageValue);
  return [
    value('dis.step', 'Step', words[stop], [], { word: true }),
    ...(apps ? [apps] : []), ...(off ? [value('dis.dep', 'Off blocks', z ? z[1] : off.at, off.plan ? [...ofPlan(s), ...(off.given ? [row('dis.dep', 'Before the plan', [off.given, sourceOf(live.departureTime(s))].filter(Boolean).join(', '))] : [])] : live.departureTime(s)?.source === 'soonest' ? [row('dis.dep', 'Off blocks', sourceOf(live.departureTime(s))!)] : passedOn(sourceOf(live.departureTime(s))), { ...(z && { unit: 'Z' }), ...(off.plan && { tag }) })] : []),
    ...(type || reg ? [value('dis.type', 'Aircraft', String(type ?? reg), [...(type && reg ? [row('more.registration', 'Registration', String(reg))] : []), ...passedOn(sourceOf(live.aircraftType(s)?.value ? live.aircraftType(s) : type ? null : live.registration(s)))], { code: true })] : []),
    ...(apps ? [] : [value('dis.net', 'Network', on ? name[0].toUpperCase() + name.slice(1) : 'Offline', [row('dis.facts', 'Flight plan', files(s, on)), ...passedOn(sourceOf(live.flownOn(s)) ?? 'your choice on Fly')], { code: true })]),
  ];
}

/** How every step stands, behind the word of the one that is there. */
function listOf(s: Snapshot, page: Page, stop: StopId, before: Before): StageList {
  const run = live.starting(s), waits = run?.held && run.heldFor ? `Waiting for ${heldWords[run.heldFor]}` : null, idle = live.trackerIdle(s);
  return { title: words[stop], rows: [
    ...before.nodes.map((n) => row('dis.state', n.label, (n.id === 'start' && waits) || before.stops[n.id].rows[0].text)), ...(idle ? [row('dis.trackerIdle', 'Not tracked yet', idle)] : []),
    ...before.stops[stop].rows.filter((r) => r.wire === 'dis.over'),
  ], ...(stop === 'connect' && readAgain(s, page)) };
}

/** What comes after the step that is there, for the list of the stop where it happens. Of one that is under way already its own list tells. */
function nextOf(s: Snapshot, before: Before, stop: StopId, unread: boolean): { id: string; row: StageRow } | null {
  const at = before.nodes.findIndex((n) => n.id === stop), next = before.nodes.slice(at + 1).find((n) => n.state !== 'done' && n.state !== 'skipped'), online = isOnline(live.start(s)?.scenario), net = calledFor('network'), as = live.callsign(s)?.value ?? live.planCallsign(s);
  if (next && next.state !== 'ahead') return null;
  const id = next ? next.id : 'off', says: Record<string, string> = {
    plan: 'The plan.', file: `Filing on ${net}, with ${live.plan(s) ? 'this' : "the plan's"} level and route.`,
    start: 'Your apps start.', connect: `Connecting to ${net}${as ? ` as ${as}` : ''}.`, off: 'The flight opens, at the stand.',
  };
  return (id === 'file' || id === 'connect') && !online ? null : { id, row: row('dis.facts', 'Next', unread ? 'Nothing until the plan is read.' : says[id]) };
}

/** The page while Dispatch is at it. Null where the flight has no step to show. */
export function dispatch(s: Snapshot, page: Page): StageDrawing | null {
  const step = stepOf(s, page), before = beforeOf(s, page, step);
  if (!before) return null;
  const stop = step?.stop ?? (before.nodes.at(-1)!.id as StopId), at = stopAt[stop], last = lastDone(before, stop), from = last ?? before.start;
  // The aircraft is on its way to the stop, and stands at it where the pilot's turn is or the network is asked. What went wrong did not get there.
  const moves = step ? movesOf(step, page, last, from) : null, here = !step || step.look === 'next' || step.look === 'failed' || step.look === 'stopped' ? from : step.look === 'turn' ? at : moves?.kind === 'ask' && stop !== 'connect' ? at : from;
  const [low, high] = BEFORE[stop], list = listOf(s, page, stop, before);
  const drawing = drawingOf(s, page, {
    says: [], list, values: valuesOf(s, page, stop), none: { wire: 'dis.step', label: 'Step', sign: '' },
    place: { at: here, placed: true }, shape: { camera: [Math.max(low, before.start - 0.35), high], own: stop, ground: true, along: null, before },
  });
  const next = nextOf(s, before, stop, !live.plan(s) && live.planReadAt(s) === 'failed'), its = next && drawing.stops[next.id], stops = its ? { ...drawing.stops, [next.id]: { ...its, rows: [...its.rows, next.row] } } : drawing.stops;
  // Never beside the small steps, which name the apps themselves.
  const signs = step && step.stop === 'start' && step.steps.length ? [] : appSigns(s, page.lost);
  return led(s, page, { ...drawing, stops, stop: page.lost ? null : endingOf(s), ...(signs.length && { apps: signs }), atc: stop === 'connect' ? drawing.atc : null }, step, last);
}

/** How it ends may be left out of the sentence only where a stop on the line has it in its list. */
function listed<T extends Pick<StageStep, 'sentence'>>(d: StageDrawing, step: T): T {
  const said = step.sentence;
  if (!said?.ends || d.line.nodes.some((n) => d.stops[n.id]?.rows.some((r) => r.label === ENDS && r.text === said.second))) return step;
  const { ends: _, ...sentence } = said;
  return { ...step, sentence };
}

/** That the booking or the plan is gone is asked of the flight, and is no step of Dispatch. */
const edgeOf = (d: StageDrawing, { key }: StageStep): { edge?: true } => (d.stop !== undefined && key !== 'standing' && key !== 'planGone' ? { edge: true } : {});

/** One button. The others are links under the words. */
function led(s: Snapshot, page: Page, d: StageDrawing, its: StageStep | null, last: number | null): StageDrawing {
  const step = its && { ...listed(d, its), ...(its.also && { also: its.also.map((x) => listed(d, x)) }) };
  const here = d.line.aircraft.at, whole = { ...d, route: here < 0 ? routeOf(s, step) : null };
  if (!step) return whole;
  // What a time away is at goes on beside the ask: its steps stand where the ask has none, its values to copy are with its own sentence.
  const off = d.step, own = { ...asked(step, page, last, here), key: step.key, ...edgeOf(d, step) }, mine = off && !own.steps.length ? { ...own, act: off.act, steps: off.steps, work: off.work, moves: off.moves } : own, said = step.sentence && withPause(s, page, step.sentence), beside = step.also ?? [], { filled, quiet, link } = d.buttons;
  // What the stage says or asks stands beside the step, not only what is more urgent. Only a line that asks nothing gives way, and in flight not to the apps.
  const answers = [step.filled, step.quiet, ...step.ways, ...step.copies].some((x) => x !== null), asks = !!off || !!step.aside || (here >= 0 && step.act === 'act.start') || !!filled || !!link || (!!d.sentence && !['working', 'plain'].includes(d.sentence.tone));
  // Without the core the step stands under that, with the time it was read.
  const both = !!said && !!d.sentence && (page.lost ? step.look !== 'next' || (asks && answers) : asks);
  if (both || beside.length > 0) {
    const questions = [step, ...beside].flatMap((x, i): StageQuestion[] => {
      // The pause is said once.
      const sentence = i === 0 && !both ? said : x.sentence;
      return sentence ? [{ key: x.key, sentence, filled: x.filled, quiet: x.quiet, ways: x.ways, copies: x.copies, wrong: !!x.wrong || x.look === 'failed', ...edgeOf(d, x) }] : [];
    });
    if (both) {
      const stage = d.sentence!, less = page.lost || step.aside ? 0 : questions.findIndex((q) => asUrgent(stage, q.sentence));
      questions.splice(less < 0 ? questions.length : less, 0, { key: 'stage', sentence: stage, filled, quiet: off ? quiet : null, ways: link ? [link] : [], copies: off?.copies ?? [], wrong: false });
    }
    return { ...whole, sentence: questions[0].sentence, activity: step.activity, step: { ...mine, ways: [], copies: [], wrong: false, questions }, buttons: { filled: null, quiet: off && both ? null : quiet, link: both ? null : link } };
  }
  const second = filled && step.filled ? [step.filled] : [];
  return {
    ...whole, sentence: page.lost ? d.sentence : mostUrgent(said, d.sentence), activity: step.activity, step: { ...mine, ways: [...second, ...step.ways] },
    buttons: { filled: filled ?? step.filled, quiet: step.quiet ?? quiet, link },
  };
}

/** The call, and what is wrong with wayPoint, beside the step or the time away, by how urgent each is. Every press keeps its place in its own question. */
export function withCall(d: StageDrawing): StageDrawing {
  const { over, step, sentence, buttons: { filled, quiet, link } } = d;
  if (!over || !sentence) return d;
  const all = [...(step?.questions ?? [{ key: 'stage', sentence, filled, quiet, answers: step?.answers, ways: [...(link ? [link] : []), ...(step?.ways ?? [])], copies: step?.copies ?? [], wrong: !!step?.wrong, ...(step?.edge && { edge: true as const }) }])];
  for (const one of over) {
    const less = all.findIndex((q) => asUrgent(one.sentence, q.sentence));
    all.splice(less < 0 ? all.length : less, 0, one);
  }
  return { ...d, sentence: all[0].sentence, step: { act: null, under: 'aircraft', steps: [], work: false, moves: null, ...step, answers: undefined, ways: [], copies: [], wrong: false, questions: all }, buttons: { filled: null, quiet: null, link: null } };
}

/** What is asked at the stand once Dispatch is through, and later in the flight: it goes over the stage that is there. */
export function withStep(s: Snapshot, page: Page, d: StageDrawing): StageDrawing {
  const step = stepOf(s, page), here = d.line.aircraft.at;
  // The route between the airports belongs to the steps: with nothing asked the stand has the line alone.
  if (!step) return d;
  const drawn = led(s, page, d, step, null), at = here < 0 && step.stop ? stopAt[step.stop] : null;
  // Its stop comes into the picture, and the aircraft stays in it.
  if (at === null || step.look === 'next' || !d.line.nodes.some((n) => n.id === step.stop)) return drawn;
  const camera = { from: at - 1.2, to: Math.max(at + 5.8, here + 0.9), rise: 0.75 };
  return { ...drawn, line: { ...d.line, camera, own: step.stop }, picture: { ...d.picture, model: { ...d.picture.model, camera, own: step.stop } } };
}

