// What is open over the page, in its order. The keys belong to the uppermost: Escape closes that one alone, and nothing under it, of today's
// page neither, hears of it.
import { aside, goRound } from './trap.ts';

export interface Open {
  box: HTMLElement;
  /** The quiet way out. It does nothing where only an answer closes. */
  close: () => void;
  /** A list or a few facts: a question that comes takes its place. */
  light: boolean;
  /** Tab closes it and goes on from what opened it. */
  leaves: () => boolean;
  /** Where the focus goes when it closes. */
  back: () => HTMLElement | null;
}

const open: Open[] = [];
let locks = 0, back: (() => void) | undefined;
const free = () => { back?.(); back = undefined; };
/** Only the uppermost can be reached. Under the lock the lock itself sees to that. */
const settle = () => {
  free();
  if (open.length && !locks) back = aside(open[open.length - 1].box);
};

function key(e: KeyboardEvent) {
  const one = open[open.length - 1];
  if (locks || e.isComposing) return;
  if (e.key === 'Escape') {
    e.preventDefault();
    e.stopImmediatePropagation();
    one.close();
  } else if (e.key === 'Tab') {
    e.stopImmediatePropagation();
    if (one.leaves()) {
      // From what opened it, which has to be in reach again first; the browser then goes on from there.
      free();
      one.back()?.focus();
      one.close();
    } else goRound(one.box, e);
  }
}

/** Puts it over what is open. Gives what takes it away. */
export function opened(one: Open): () => void {
  if (!open.length) window.addEventListener('keydown', key, true);
  if (!one.light) [...open].reverse().forEach((other) => { if (other.light) other.close(); });
  open.push(one);
  settle();
  return () => {
    open.splice(open.indexOf(one), 1);
    settle();
    if (!open.length) window.removeEventListener('keydown', key, true);
  };
}

/** The lock lies over all of it, also over what opens later. Gives what ends that. */
export function lockOver(): () => void {
  locks++;
  settle();
  return () => {
    locks--;
    settle();
  };
}

/** Where the focus was, for what opens now: in a list that closes with it, what opened that list. */
export function whence(): HTMLElement | null {
  const at = document.activeElement as HTMLElement | null, list = open.find((o) => o.light && o.box.contains(at));
  return list ? list.back() : at === document.body ? null : at;
}
