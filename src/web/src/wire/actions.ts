// The one way from a control of the new pages to the core. press() finds the row of the map, asks where the page is, drops a press that
// is made twice, sends it through answer.ts, gives the answer to the session and the core's refusal back as a sentence.
import { CoreError, post } from '../answer.ts';
import { NOT_NOW, WINDOW_ROUTES } from '../onThePc.ts';
import type { Session } from '../session.ts';
import type { Snapshot } from '../state.ts';
import { may, placeOf } from './place.ts';
import { rowOf, type AnswerOf, type ArgsOf, type PressId, type SentId } from './presses/index.ts';
import type { ActivityId } from './rows.ts';
import { live } from './select.ts';

/** What the core said to a press it did not do: its words, and the one line the pilot can act on. */
export interface Refusal { says: string; fix: string | null; waitSeconds: number; code: string }

/** What became of a press. Only `refused` has something to say. */
export type Outcome<Answer> =
  | { end: 'done'; answer: Answer }
  | ({ end: 'refused' } & Refusal)
  /** The page is locked: the lock card is the answer. */
  | { end: 'locked' }
  /** It runs already, or another press of the flight or of the setup does. Nothing was sent. */
  | { end: 'dropped' }
  /** A newer press of the same control tells how it went. */
  | { end: 'overtaken' }
  /** It is pressed on the PC only. Nothing was sent. */
  | { end: 'notHere' }
  /** The connection is lost. Nothing was sent. */
  | { end: 'lost' }
  /** The pilot answered the tablet's question with Not now. Nothing was sent. */
  | { end: 'notNow' }
  /** A link: the browser follows it by itself. */
  | { end: 'link' };

/** A press on its way, for its control and the sentence to show it. */
export interface Running { id: PressId; args: unknown; works: ActivityId }

/** The page of a site outside, opened by the PC. The first of the routes that open a window. */
const openOnThePc = WINDOW_ROUTES[0];

export function createActions(session: Session) {
  let running: readonly (Running & { key: string })[] = [];
  const newest = new Map<PressId, number>();
  const refusals = new Map<PressId, { refusal: Refusal; args: unknown }>();
  const listeners = new Set<() => void>();
  const tell = () => listeners.forEach((l) => l());

  const keyOf = (id: PressId, args: unknown) => rowOf(id).each?.(args) ?? '';
  const waits = (id: PressId, args: unknown) => {
    const { with: group } = rowOf(id);
    return running.some((r) => (r.id === id && r.key === keyOf(id, args)) || (!!group && rowOf(r.id).with === group));
  };

  /** A refusal ends with its countdown or notice, with its flight, and with the lock. */
  const over = (id: PressId, args: unknown): boolean => {
    const { snapshot, lock } = session.getState();
    if (lock.locked) return !rowOf(id).locked;
    if (!snapshot) return false;
    const row = rowOf(id);
    return row.over ? row.over(snapshot, args) : row.with === 'flight' && live.flightId(snapshot) !== (args as { flight: string }).flight;
  };
  const unsubscribe = session.subscribe(() => {
    const gone = [...refusals].filter(([id, { args }]) => over(id, args));
    if (gone.length === 0) return;
    for (const [id] of gone) refusals.delete(id);
    tell();
  });

  async function press<Id extends SentId>(id: Id, ...given: ArgsOf<Id>): Promise<Outcome<AnswerOf<Id>>> {
    const row = rowOf(id);
    const args: unknown = given[0];
    const { lock, lost } = session.getState();
    if (lock.locked && !row.locked) return { end: 'locked' };
    if (!may(id, placeOf(lock))) return { end: 'notHere' };
    if (lost) return { end: 'lost' };
    if (row.leads && !__TABLET__) return { end: 'link' };
    if (waits(id, args)) return { end: 'dropped' };

    const mine = { id, args, key: keyOf(id, args), works: row.works ?? 'act.press' as const };
    const turn = (newest.get(id) ?? 0) + 1;
    newest.set(id, turn);
    running = [...running, mine];
    refusals.delete(id);
    tell();
    const overtaken = () => !!row.newest && newest.get(id) !== turn;
    try {
      const answer = await (row.leads ? leave(row.leads(args)) : row.send!(args, session));
      // Late or not, a snapshot goes to the session: it keeps the newer of the two.
      if (row.snapshot) session.take(answer as Snapshot);
      return overtaken() ? { end: 'overtaken' } : { end: 'done', answer: answer as AnswerOf<Id> };
    } catch (e) {
      if (!(e instanceof CoreError)) throw e;
      if (e.code === 'locked') return { end: 'locked' };
      if (e.code === NOT_NOW) return { end: 'notNow' };
      if (overtaken()) return { end: 'overtaken' };
      const refusal: Refusal = { says: e.message, fix: e.fix, waitSeconds: e.waitSeconds, code: e.code };
      if (!over(id, args)) refusals.set(id, { refusal, args });
      return { end: 'refused', ...refusal };
    } finally {
      running = running.filter((r) => r !== mine);
      tell();
    }
  }

  return {
    press,
    /** The presses on their way, the first first. */
    running: (): readonly Running[] => running,
    /** Whether a press on this control would send nothing now: its control is not to be pressed. */
    waits: <Id extends SentId>(id: Id, ...given: ArgsOf<Id>): boolean => session.getState().lost || waits(id, given[0]),
    /** What the core refused last at this control, while it still counts. */
    refusal: (id: SentId): Refusal | null => refusals.get(id)?.refusal ?? null,
    /** Another page: what was refused on the last one is over. */
    leave: () => {
      refusals.clear();
      tell();
    },
    subscribe: (listener: () => void) => {
      listeners.add(listener);
      return () => { listeners.delete(listener); };
    },
    stop: unsubscribe,
  };
}

const leave = ([name, id]: readonly [name: string, id?: string]) => post<unknown>(openOnThePc, { name, id });

export type Actions = ReturnType<typeof createActions>;
