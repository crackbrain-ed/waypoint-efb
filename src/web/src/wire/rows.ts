// What a row of the maps holds. The maps say of every value, press and activity of the new pages where it comes from and where it
// goes; the tests beside them hold them to the core (contract.test.ts) and to what is drawn (coverage.test.ts).
import type { PcPage } from '../onThePc.ts';
import type { Session } from '../session.ts';
import type { Snapshot } from '../state.ts';
import type { ReaderId } from './select.ts';

/** A task of the plan. */
export type Task = `${'A' | 'B' | 'C' | 'D' | 'E' | 'F' | 'G' | 'H' | 'V'}${number}${'' | 'a' | 'b'}`;

/** A source the core does not give yet: the field, where it will stand, and the task that brings it. "values.x" is a live value. */
export interface Coming { source: `${string}.${string}`; task: Task }

/**
 * How often a source can change: with every snapshot, with the network's round of 15 s, every 30 s, after a press, when a step of
 * the core changes, each minute, when its page is opened, or once for a flight.
 */
export type Pace = 'snap' | '15 s' | '30 s' | 'press' | 'step' | 'minute' | 'open' | 'once';

/** What stands there when it can't be read: its place closes, the plan's value with the tag "plan", a short sign, or as said. */
export type Missing = 'hide' | 'plan' | 'never' | { sign: string } | { says: string };

export interface ValueRow {
  shows: string;
  /** Its sources, by their readers. */
  reads: readonly ReaderId[];
  /** What it takes from the page itself, not from the core. */
  page?: string;
  /** The functions that make its words: of today, by file and name, or the new file that will hold them. */
  shape: readonly string[];
  missing: Missing;
  /** What an old reading looks like: the last figure, muted, or as said. Left out where it can't be old. */
  stale?: 'mute' | { sign: string } | { says: string };
  pace: Pace;
  newInCore?: readonly Coming[];
  /** The task that draws it. Taken away with the scene that does. */
  until?: Task;
}

/** The kind of control that sets a value; `field` is a text or a number that is typed and saved. Pressing one never leads to a value the pilot has not seen. */
export type Kind = 'switch' | 'choice' | 'box' | 'slider' | 'field';

export interface PressRow<A = never> {
  /** The control, and what it does. */
  on: string;
  does: string;
  /** Who may press it: only a page on this PC, or a phone and the tablet as well. */
  who: 'pc' | 'all';
  /** Kept to the PC by the page alone: the core would take it from a device. Why. */
  pageOnly?: string;
  kind?: Kind;
  /** Whether a window opens on the PC's screen. The tablet asks before it is sent (answer.ts). */
  opens?: 'yes' | 'may';
  /** Sends it, through a function of answer.ts or the session. Left out for a press that stays in the page. */
  send?: (args: A, session: Session) => Promise<unknown>;
  /** A link to a site outside: the browser follows it. In the tablet the PC opens it, by this name. */
  leads?: (args: A) => PcPage;
  /** The answer is a snapshot: the page takes it, unless it holds a newer one. */
  snapshot?: true;
  /** While one of a flight, or of the setup, runs, the others of it are dropped. */
  with?: 'flight' | 'setup';
  /** What tells two presses of it apart: only the same one is dropped while the first runs. Without it, any is. */
  each?: (args: A) => string;
  /** Of two that run, only the newer one's answer or refusal is told. */
  newest?: true;
  /** A control that is dragged: while another write of its group runs it waits, and only the last value goes out, with the version that write left. */
  lastWaits?: true;
  /** The refusal is over: the countdown or the notice it was about is not the one that shows. */
  over?: (s: Snapshot, args: A) => boolean;
  /** It works on a locked page. */
  locked?: true;
  /** wayPoint works on it: the activity that shows how far it is. A press without one is short: act.press. */
  works?: ActivityId;
  until?: Task;
}

export type ActivityId =
  | 'act.book' | 'act.jumpseat' | 'act.plan' | 'act.read' | 'act.file' | 'act.start' | 'act.tracker' | 'act.connect' | 'act.leave' | 'act.back'
  | 'act.report' | 'act.disconnect' | 'act.closing'
  | 'act.lists' | 'act.sessions' | 'act.switch' | 'act.scan' | 'act.update' | 'act.backup' | 'act.real' | 'act.press' | 'act.history';
