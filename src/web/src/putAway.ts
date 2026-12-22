// The tablet put away: nothing is drawn, so no animation frame comes, but the script lives on. The page then closes its
// connection and holds its timers; at the first frame it is up to date again. Only in the tablet's version.

/** It looks once a second whether the frame it asked for came. A page that only stands still gets its frame. */
export const LOOK_MS = 1000;
/** Looks in a row without a frame. Counted, not timed: a script that was held up for long finds one look, not three. */
export const MISSES = 3;

interface Rest { sleep: () => void; wake: () => void }
const resting = new Set<Rest>();
/** What stops while the tablet is put away; gives back what ends that. */
export function rests(what: Rest): () => void {
  resting.add(what);
  return () => { resting.delete(what); };
}

type Win = Pick<Window, 'setTimeout' | 'clearTimeout' | 'setInterval' | 'clearInterval' | 'requestAnimationFrame' | 'performance'>;
interface Timer { run: () => void; every: number | null; due: number; real?: number }

/** Puts timers that can be held in place of the window's own. Their ids are below zero: none is the browser's. */
function holdable(win: Win) {
  const set = win.setTimeout.bind(win), clear = win.clearTimeout.bind(win);
  const timers = new Map<number, Timer>();
  let last = 0, held = false;
  const arm = (id: number, t: Timer) => {
    t.real = set(() => {
      if (t.every === null) timers.delete(id);
      else {
        t.due = win.performance.now() + t.every;
        arm(id, t);
      }
      t.run();
    }, Math.max(0, t.due - win.performance.now()));
  };
  const add = (again: boolean) => (run: (...args: unknown[]) => void, ms = 0, ...args: unknown[]) => {
    const t: Timer = { run: () => run(...args), every: again ? ms : null, due: win.performance.now() + ms };
    timers.set(--last, t);
    if (!held) arm(last, t);
    return last;
  };
  const drop = (id?: number) => {
    const t = timers.get(id!);
    clear(t ? t.real : id);
    timers.delete(id!);
  };
  Object.assign(win, { setTimeout: add(false), setInterval: add(true), clearTimeout: drop, clearInterval: drop });
  return {
    hold() { held = true; timers.forEach((t) => clear(t.real)); },
    /** What came due meanwhile runs at once, the rest when it is due. */
    go() { held = false; timers.forEach((t, id) => arm(id, t)); },
  };
}

export function watchFrames(win: Win) {
  const later = win.setTimeout.bind(win);
  const timers = holdable(win);
  let came = true, missed = 0;
  const frame = () => {
    came = true;
    if (missed < MISSES) return;
    timers.go();
    resting.forEach((r) => r.wake());
    look();
  };
  const look = () => {
    if (came) {
      came = false;
      missed = 0;
      win.requestAnimationFrame(frame);
    } else if (++missed === MISSES) {
      resting.forEach((r) => r.sleep());
      timers.hold();
      // No look any more: the frame still asked for is what wakes the page.
      return;
    }
    later(look, LOOK_MS);
  };
  look();
}
