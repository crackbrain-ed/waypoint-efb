// The steps of Dispatch as the ticket lists them: at most one is open, and it holds the ask that goes with it. Pure.
import type { AskItem, AskQueueView } from './asks.ts';
import { chainProgress, shortTime, type ChainId } from './flyModel.ts';
import { ASK } from './oldNames.ts';
import type { PlanAsk, Snapshot, Starting } from './state.ts';
import { alreadyWords, doneWords, heldWords, missingWords, runHalted, runShort } from './startRun.ts';
import { isAirline, networkOf } from './viewModel.ts';

export type Tone = 'needs' | 'differs' | 'failed' | 'done';

export interface RunRow {
  /** The step, or the ask that belongs to none. */
  key: string;
  title: string;
  state: 'waiting' | 'working' | 'needs' | 'limited' | 'done' | 'off';
  /** Its number, for the mark. */
  mark: number | null;
  /** The word at its end; null where the mark says it. */
  word: string | null;
  tone: Tone | null;
  /** The ask drawn in it. */
  item: AskItem | null;
  open: boolean;
}

/** The step an ask belongs to; null for one that is the pilot's own, beside what Dispatch does. */
export function stepOfAsk(item: AskItem, scenario: string | null | undefined): ChainId | null {
  switch (item.id) {
    case 'makePlan': return isAirline(scenario) && item.ask?.window !== 'booked' ? 'book' : 'plan';
    case 'submitFiling': return 'file';
    case 'connect': return 'connect';
    case 'sim': case 'startRest': case ASK.startWeather: case 'startMsfs': case ASK.startClient: case ASK.startTracker: return 'start';
    default: return null;
  }
}

/** wayPoint is at it, and there is nothing to press. */
export const askWorks = (ask: PlanAsk): boolean =>
  ask.window === 'working' || (ask.window === 'booked' && !ask.reads) || (ask.id === 'connect' && !!ask.countdown);

function startWord(run: Starting | null | undefined): string | null {
  if (!run) return null;
  if (run.held) return run.heldFor ? `Waiting for ${heldWords[run.heldFor]}` : null;
  if (run.sim === 'notReady') return 'MSFS not ready';
  if (run.sim === 'closed') return 'MSFS closed';
  if (!run.live && missingWords(run)) return missingWords(run);
  return [run.live ? `${run.up} of ${run.of} running` : doneWords(run), alreadyWords(run)].filter(Boolean).join(', ');
}

/**
 * The rows in order and what waits behind them. Open is, the first that applies: an ask that counts down or was brought
 * forward, the jumpseat (it comes before the booking), the step the current ask belongs to, the step that is at work or
 * needs the pilot, and at last an ask of the pilot's own.
 */
export function runRows(snapshot: Snapshot, queue: AskQueueView, front: string | null): { rows: RunRow[]; later: AskItem[] } {
  const flight = snapshot.flight!;
  const scenario = flight.start?.scenario;
  const run = flight.starting;
  const chain = chainProgress(snapshot, '');
  // Connected once, and off again without wayPoint's doing.
  const off = !!flight.away?.unasked && flight.away.offline;
  const current = queue.current;
  const all = [...(current ? [current] : []), ...queue.later];
  const of = (id: ChainId) => all.find((i) => stepOfAsk(i, scenario) === id) ?? null;

  const takes = !!current && (!!current.ask?.countdown || current.id === front || current.id === 'jumpseat');
  const at = current ? stepOfAsk(current, scenario) : null;
  const live = chain.find((s) => s.state === 'needs' || s.state === 'working');
  const openKey = takes ? at ?? current!.id : at ?? live?.id ?? current?.id ?? null;

  const rows: RunRow[] = chain.map((s, i) => {
    // An ask that is open says where its step is, whatever else was seen of it.
    const item = of(s.id);
    const open = s.id === openKey;
    const base = { key: s.id, title: s.name, mark: i + 1, item, open };
    if (s.id === 'start') {
      const failed = run?.sim === 'notReady' || run?.sim === 'closed' || !!run && !run.live && run.tools.some((t) => t.state === 'didntStart' && run.missing.includes(t.id));
      const state = failed || runHalted(run) || item ? 'needs' : s.state;
      const tone = failed ? 'failed' : state === 'needs' ? 'needs' : null;
      return { ...base, state, tone, word: !failed && state === 'needs' && !runShort(run) ? 'Needs you' : startWord(run) };
    }
    if (s.id === 'connect' && off) return { ...base, state: 'needs', tone: 'needs', word: `Off ${networkOf(scenario)}` };
    const ask = item?.ask;
    if (ask?.window === 'limited') return { ...base, state: 'limited', tone: null, word: !open && ask.until ? `Until ${shortTime(ask.until)}Z` : null };
    // What the pilot has to do is told by the ask, not guessed from the step.
    const reading = ask?.id === 'makePlan' && flight.planRead?.state === 'checking';
    const state = !ask ? s.state : ask.countdown || askWorks(ask) || reading ? 'working' : 'needs';
    if (state === 'needs') return { ...base, state, word: ask?.differs ? 'Differs' : 'Needs you', tone: ask?.differs ? 'differs' : 'needs' };
    return { ...base, state, tone: null, word: state === 'off' ? 'Skipped' : null };
  });

  // The connect ask and its step share a name: an ask with a step is never a row of its own.
  const own = current && !at && openKey === current.id ? current : null;
  if (own) {
    const row: RunRow = { key: own.id, title: own.title, state: 'needs', mark: null, word: 'Needs you', tone: 'needs', item: own, open: true };
    if (own.id === 'jumpseat') rows.unshift(row);
    else rows.push(row);
  }
  if (!own && !off && chain.every((s) => s.state === 'done' || s.state === 'off'))
    rows.push({ key: 'all', title: 'Dispatched', state: 'done', mark: null, word: null, tone: 'done', item: null, open: true });
  return { rows, later: all.filter((i) => i !== own && stepOfAsk(i, scenario) === null) };
}

/**
 * The ask's line without its button's name: on the ticket the button stands right under it. "Press Look at the form to check it and
 * file it there." is "Check it and file it there."
 * Only where what is left is a sentence of its own: any other line stays whole. So does one that tells what the press does, as in
 * "Press Book it for me: wayPoint looks once more.": without its button it would read as if that happens by itself.
 */
export function withoutPress(line: string, words: string | null | undefined): string {
  const at = words ? line.indexOf(`Press ${words}`) : -1;
  if (at < 0) return line;
  const after = line.slice(at + 'Press '.length + words!.length);
  // It says no more than the button, or what follows the colon is the pilot's to do.
  const alone = /^( to see( why| it)?( there)?)?\.(\s+|$)|^: (?=make the plan there\b)/.exec(after);
  // What else is to be done: a word that asks for it. One that weighs the button against another, or only names the next button, is not.
  const more = /^(, | to | and )(?!then\b|go on\b|or\b)[a-z]+ (?![^.;]*\bor [A-Z])/.exec(after);
  if (!alone && !more) return line;
  const rest = after.slice(alone ? alone[0].length : more![1].length);
  // wayPoint and myVATSIM keep their small letter.
  const said = /^(wayPoint|myVATSIM|vAMSYS|vPilot)\b/.test(rest) ? rest : rest.charAt(0).toUpperCase() + rest.slice(1);
  return `${line.slice(0, at)}${said}`.trim();
}
