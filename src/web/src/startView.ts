// What the page before a flight takes from above: the draft that a look elsewhere and a lock leave as it was, what it reads without a press,
// and the way from an answer of the new presses to what useFly.ts waits for.
import { createContext } from 'react';
import { CoreError, type ListCalls } from './answer.ts';
import type { EventsFlight } from './events.ts';
import { emptyDraft, type StartDraft } from './startFields.ts';

/** What goes between Fly and the page of the events. It outlives both. */
export interface EventsBetween {
  /** The flight that was chosen on Fly when the page was opened. Null: none was, or the window was opened anew. */
  flight: EventsFlight | null;
  /** The airport that is chosen on the page. */
  airport: string | null;
  /** `airport`: the one whose line in the foot was pressed. */
  open: (flight: EventsFlight | null, airport?: string | null) => void;
  show: (airport: string) => void;
  back: () => void;
  /** "Flights to" an airport leads back to Fly, which takes it from `wanted` once. */
  fly: (airport: string) => void;
  wanted: { current: string | null };
}

export interface StartView {
  draft: StartDraft;
  change: (next: (now: StartDraft) => StartDraft) => void;
  /** What the core holds already. Neither asks a service for anything. */
  reads: Pick<ListCalls, 'view' | 'profiles' | 'events'>;
  events?: EventsBetween;
  /** "Fly on from here" led here: the cursor goes to where to. The page that has done so takes it back. */
  flownOn?: { current: boolean };
}
export const StartContext = createContext<StartView | null>(null);
export const noStart: StartView = { draft: emptyDraft, change: () => {}, reads: { view: () => Promise.reject(new CoreError('')) } };

/** How a press ended, as wire/actions.ts tells it. */
type End<T> = { end: 'done'; answer: T } | { end: 'refused'; says: string; fix: string | null; waitSeconds: number; code: string } | { end: string };
/** Its answer, or the refusal thrown as answer.ts throws it. Where nothing was sent there is no answer: `instead` gives what the core holds. */
export async function answered<T>(press: Promise<End<T>>, instead: () => Promise<T>): Promise<T> {
  const out = await press;
  if (out.end === 'done') return (out as { answer: T }).answer;
  if (out.end === 'refused') { const r = out as Extract<End<T>, { end: 'refused' }>; throw new CoreError(r.says, 0, r.code, r.waitSeconds, r.fix); }
  return instead();
}
/** The same for a press whose answer nobody waits for. */
export const done = (press: Promise<End<unknown>>): Promise<void> => answered<unknown>(press, async () => undefined).then(() => undefined);
