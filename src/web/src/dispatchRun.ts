// The steps of Dispatch as the ticket lists them: at most one is open, and it holds the ask that goes with it. Pure.
import type { AskItem, AskQueueView } from './asks.ts';
import { chainProgress, shortTime, type ChainId, type ChainStep } from './flyModel.ts';
import type { PlanAsk, Snapshot, Starting } from './state.ts';
import { alreadyWords, doneWords, heldWords, missingWords, runHalted, runShort } from './startRun.ts';
import { isAirline } from './viewModel.ts';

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
    case 'sim': case 'startRest': case 'startActiveSky': case 'startMsfs': case 'startVpilot': case 'startPegasusApp': return 'start';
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
    if (s.id === 'connect' && off) return { ...base, state: 'needs', tone: 'needs', word: 'Off VATSIM' };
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
 * The ask's line without its button's name: on the ticket the button stands right under it. "Press Sign in to VATSIM:
 * wayPoint goes on by itself after that." is "wayPoint goes on by itself after that."
 */
export function withoutPress(line: string, words: string | null | undefined): string {
  const at = words ? line.indexOf(`Press ${words}`) : -1;
  if (at < 0) return line;
  const after = line.slice(at + 'Press '.length + words!.length);
  // A sentence that weighs the button against another way is said as it is.
  if (/^( then)?,? or |^ then\b|^ to go on/.test(after)) return line;
  const rest = after.replace(/^ to see( why| it)?( there)?\.\s*/, '').replace(/^\.\s*/, '').replace(/^(:|,| to| and) (then )?/, '');
  // wayPoint and myVATSIM keep their small letter.
  const said = /^(wayPoint|myVATSIM|vAMSYS|vPilot)\b/.test(rest) ? rest : rest.charAt(0).toUpperCase() + rest.slice(1);
  return `${line.slice(0, at)}${said}`.trim();
}

/** A phone has room for one row of what is through: "Booked and planned". Fewer than two stay as they are. */
export function together(rows: RunRow[]): RunRow[] {
  const words: Record<string, string> = { book: 'booked', plan: 'planned', file: 'filed', connect: 'connected' };
  const through = rows.filter((r) => r.state === 'done' && !r.open && words[r.key]);
  if (through.length < 2) return rows;
  const said = through.map((r) => words[r.key]);
  const title = `${said.slice(0, -1).join(', ')} and ${said.at(-1)}`;
  const row: RunRow = { key: 'through', title: title.charAt(0).toUpperCase() + title.slice(1), state: 'done', mark: null, word: null, tone: null, item: null, open: false };
  return rows.flatMap((r) => (r === through[0] ? [row] : through.includes(r) ? [] : [r]));
}
