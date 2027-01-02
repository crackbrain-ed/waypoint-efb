// What stands under a stop and beside the presses of a step, in words: so many of the small steps as there is room for, and the
// link that opens the values to copy.
import { shortened } from '../../stage/activity.ts';
import type { StageButton } from '../../stage/buttons.ts';
import type { StageAsk, StageQuestion } from '../../stage/dispatch.ts';
import type { StageDrawing } from '../../stage/model.ts';
import type { StageSentence } from '../../stage/sentence.ts';
import type { SmallStep } from '../../stage/step.ts';
import { inOrder } from '../../stage/stepNote.ts';
import { SIM } from '../../tools.ts';
import type { StepsWords } from '../../ui/line/StepsUnder.tsx';
import type { PressId } from '../../wire/presses/index.ts';

export const stepWords: StepsWords = {
  states: { toCome: 'to come', work: 'at work', done: 'done', turn: 'your turn', failed: 'failed', stopped: 'stopped', unknown: 'not known' }, turn: 'Your turn', all: 'All steps',
};
/** The small steps of the start are the apps themselves. */
const appWords: StepsWords = { ...stepWords, states: { ...stepWords.states, work: 'starting', done: 'running', stopped: 'not running' }, all: 'Your apps' };
export const wordsOf = (step?: { steps: readonly SmallStep[] } | null): StepsWords => (step?.steps.some((x) => x.app) ? appWords : stepWords);
/** What is said of a sign under Launch, where it has no words of its own. */
export const signWords = { notRunning: 'not running', running: 'running', failed: "didn't start", unknown: 'not known' };
/** So many steps stand under a stop. The others are counted, and one press away. */
export const STEP_ROWS = { phone: 4, wide: 7 };
/** On a small PC a list with more lines than this has its first rows, and the rest as a count. */
const SMALL_PC = { rows: 4, apps: 5, steps: 6 };
/** All the apps up to so many; of more, one less and what is left as a count. */
const APP_ROWS = 6;
/** On a phone the ways out need the room while something is asked. The count is one of them. */
const ASKED_ROWS = 3;
// The sentence calls the sim MSFS, whichever it is.
const isNamed = (x: SmallStep, named: string) => named.includes(x.name) || (x.app?.icon === SIM && /\bMSFS\b/.test(named));
/** The apps it is asked about, then those at work. */
function askedApps(all: readonly SmallStep[], named: string): SmallStep[] {
  if (all.length <= ASKED_ROWS) return [...all];
  const rank = (x: SmallStep) => (x.state === 'done' || x.state === 'toCome' ? 3 : isNamed(x, named) ? 0 : x.state === 'work' ? 2 : 1);
  const first = all.filter((x) => rank(x) < 3).sort((a, b) => rank(a) - rank(b)), kept = (first.length ? first : all).slice(0, ASKED_ROWS - 1);
  return all.filter((x) => kept.includes(x));
}
/** Several of them with a press by name over the line stand there, and the rows have no room beside those presses. */
type Ask = Pick<StageAsk, 'under' | 'steps' | 'act' | 'work' | 'asks' | 'questions'> & Partial<Pick<StageAsk, 'ways'>>;
const namedAbove = (step: Ask) => {
  const own = [...(step.ways ?? []), ...(step.questions ?? []).flatMap((q) => q.ways)].filter((b) => b.press === 'more.bring');
  return step.steps.filter((x) => own.some((b) => b.label.includes(x.name))).length > 1;
};

export interface UnderStop { under: string; steps: SmallStep[]; work: boolean; before?: string; after?: string }
/** `room`: true on a phone, 'small' on a small PC. `said`: the sentence over the line, and what stands under it. A phone has no room to say the same twice. */
export function underStop(step: Ask | null | undefined, room: boolean | 'small', ...said: (string | undefined)[]): UnderStop | null {
  if (!step || step.steps.length === 0) return null;
  const phone = room === true, apps = step.steps.some((x) => x.app), stand = [...said, ...(step.questions ?? []).map((q) => q.sentence.text)];
  const named = stand.join(' '), few = phone && apps && !!step.asks;
  if (few && namedAbove(step)) return null;
  // The sentence is about the only one that failed, and says why.
  const one = apps && step.steps.filter((x) => x.words).length === 1 ? step.steps.find((x) => x.words && named.includes(x.name)) : undefined, row = one && { ...one, words: undefined };
  const all = step.steps.map((x) => (x === one ? row! : x)), { shown, hidden } = few ? { shown: askedApps(all, named), hidden: { done: 0, toCome: 0, stopped: 0 } } : room === 'small' && all.length > (apps ? SMALL_PC.apps : SMALL_PC.steps) ? shortened(all, SMALL_PC.rows, (x) => apps && isNamed(x, named)) : shortened(all, apps ? (all.length > APP_ROWS ? APP_ROWS - 1 : APP_ROWS) : phone ? STEP_ROWS.phone : STEP_ROWS.wide), more = all.length - shown.length;
  const after = apps ? (more ? `${more} more` : '') : [hidden.toCome && `${hidden.toCome} to come`, hidden.stopped && `${hidden.stopped} ${stepWords.states.stopped}`].filter(Boolean).join(', ');
  // Within a row what is said goes on after the name.
  const rows = shown.map(({ said, ...s }) => ({ ...s, ...(said && { said: s.state === 'failed' ? 'did not start'.concat(/, last read .*$/.exec(said)?.[0] ?? '') : said[0].toLowerCase() + said.slice(1) }) }));
  return { under: step.under, steps: phone ? rows.map(({ words, ...s }) => ({ ...s, ...(words && !stand.includes(words) && { words }) })) : rows, work: step.work, ...(!apps && hidden.done > 0 && { before: `${hidden.done} ${stepWords.states.done}` }), ...(after && { after }) };
}

/** A phone has no room for it, and it is in Settings too. */
export const NOT_ON_A_PHONE: readonly string[] = ['report.open'];
const button = (press: PressId, label: string, icon: string, disabled = false): StageButton => ({ press, label, icon, args: {}, disabled });
/** The link that opens the values a form needs. */
export const VALUES = button('dis.values', 'Values to copy', 'copy');
const report = (lost: boolean) => button('report.open', 'Report a problem', 'external', lost);
/** Today's "Stop": the same question as in More, which says what goes and what stays. */
export const haltOf = (stop: StageDrawing['stop']): StageButton | null => (stop?.kind === 'tonight' ? button('more.tonight', 'Stop for tonight', 'x') : stop ? button(stop.kind === 'cancel' ? 'more.cancel' : 'more.end', 'Stop Dispatch', 'x') : null);

export interface Asked { key: string; text: string; filled: StageButton | null; quiet: StageButton | null; answers: StageButton[]; ways: StageButton[]; copies: StageQuestion['copies']; wrong: boolean; /** Its button stands under the words. */ below: boolean }
export const ONE = 'one';
/** What is asked, as one list: the questions that stand together, or the one sentence. `here`: whether a press may go out from this device. */
export const askedOf = ({ sentence, buttons, step }: Pick<StageDrawing, 'sentence' | 'buttons' | 'step'>, here: (b: StageButton) => boolean): Asked[] => {
  const one: Omit<StageQuestion, 'sentence'> & { sentence: StageSentence | null } = { key: ONE, sentence, ...buttons, answers: step?.answers, ways: [...(buttons.link ? [buttons.link] : []), ...(step?.ways ?? [])], copies: step?.copies ?? [], wrong: !!step?.wrong, edge: step?.edge }, may = (b?: StageButton | null) => (b && here(b) ? b : null);
  return (step?.questions ?? [one]).map(({ sentence: said, key, filled, quiet, answers = [], ways, copies, wrong, edge }) => ({ key, text: said?.text ?? '', filled: may(filled), quiet: may(quiet), answers: answers.filter(here), ways: ways.filter(here), copies, wrong: !!wrong, below: !!said && !edge }));
};
const AWAY = 'away.leave';
/** For the whole flight, so it stands at the right edge, whatever is asked. */
export const awayOf = (asked: Asked[]): StageButton | null => asked.find((q) => q.quiet?.press === AWAY)?.quiet ?? null;
export interface Note<B> { filled: B | null; quiet: B | null; answers: B[]; outs: Record<'on' | 'without' | 'stop', B[]>; below: boolean }
/** The presses of each of them. One button on the page is filled, that of the first. */
export function notesOf(asked: Asked[], lost: boolean): Note<StageButton>[] {
  const first = asked.findIndex((q) => q.filled);
  return asked.map((q, i) => {
    const { on, without, stop } = inOrder(q.ways), own = q.filled && i !== first ? [q.filled] : [];
    return { filled: own.length ? null : q.filled, quiet: q.quiet?.press === AWAY ? null : q.quiet, answers: q.answers, below: q.below, outs: { on: [...own, ...on, ...(q.copies.length ? [VALUES] : []), ...(q.wrong ? [report(lost)] : [])], without, stop } };
  });
}
