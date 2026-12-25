// The one clock for movement, and the only file that may ask the browser for frames: they cost the sim. It asks only while
// something is on its way. Hidden, in still mode and when nothing changed it asks for none. It draws at most `FRAMES` a second, and it looks how long
// the frames take: where they are late for long, one movement after another stands (the ladder), so the sim has the PC.

/** What stands, in this order, when the frames stay late. The last is not a movement: the sky is then the flat ground. */
export const LADDER = ['weather', 'activity', 'digits', 'camera', 'aircraft', 'sky'] as const;
export type Moving = typeof LADDER[number];
/** Drawn a second at the most; a frame that takes so many milliseconds is late; late for so long, one more thing stands; and how often it looks. */
export const FRAMES = 30, LATE = 40, LONG = 5000, LOOK = 2000;
/** No look for so long: what was late before says nothing of now. */
const APART = LOOK * 1.5;

export interface Ladder {
  /** How many of `LADDER` stand: 0 is all movement. */
  step: () => number;
  stands: (what: Moving) => boolean;
  /** Frames took so long, by their mean, at this moment. */
  took: (ms: number, now: number) => void;
  /** Everything moves again: another flight, or the pilot's own press. Nothing else goes back up. */
  reset: () => void;
  /** Calls when the step is another one. */
  onStep: (changed: () => void) => () => void;
}
export function makeLadder(): Ladder {
  let step = 0, since: number | null = null, last = 0;
  const told = new Set<() => void>(), to = (next: number) => { since = null; if (next !== step) { step = next; for (const tell of [...told]) tell(); } };
  return {
    step: () => step,
    stands: (what) => LADDER.indexOf(what) < step,
    took(ms, now) {
      if (step === LADDER.length || !(ms > LATE)) { since = null; return; }
      if (since === null || now - last > APART) since = now;
      last = now;
      if (now - since >= LONG) to(step + 1);
    },
    reset: () => to(0),
    onStep(changed) { told.add(changed); return () => { told.delete(changed); }; },
  };
}

/** What the clock needs of the page; a test gives its own. */
export interface ClockPage {
  ask: (frame: (now: number) => void) => number;
  drop: (id: number) => void;
  hidden: () => boolean;
  still: () => boolean;
  /** Something moves by its style, without this clock. */
  moving?: () => boolean;
  now?: () => number;
  /** Calls when the page is hidden or shown again. */
  onHidden: (changed: () => void) => void;
}
interface Movement { draw: (way: number) => void; ms: number; began: number | null }
export interface LineClock {
  /** False where a change is drawn at once. */
  moves: () => boolean;
  /** Draws from 0 to 1 and ends with exactly 1. Hidden or still: 1 at once, and nothing more. The answer stops it where it is. */
  run: (draw: (way: number) => void, ms?: number) => () => void;
  /** What the ladder has made stand. */
  stands: Ladder['stands'];
  /** A reading came. While a style moves something it takes the time of a few frames, now and then: nothing else says how long those take. */
  look: () => void;
}

/** As --wl-motion-long. */
export const GLIDE = 420;
/** The frames of one look; the time between two draws is a little less than its share, as a screen is never exact. */
const FEW = 5, BETWEEN = 1000 / FRAMES - 4;

export function makeClock(page: ClockPage, ladder: Ladder = makeLadder()): LineClock {
  const running = new Set<Movement>();
  let asked: number | null = null, looks = 0, looked = -Infinity, drawn = -Infinity;
  /** The first and the last frame of those that follow each other, and how many came after the first. */
  let first = 0, last = 0, after = -1;
  const seen = () => !page.hidden() && !page.still(), moves = () => seen() && !ladder.stands('aircraft');
  /** What the frames took. The time to the first is no frame's. */
  const say = () => { if (after > 0) ladder.took((last - first) / after, last); after = -1; };
  const rest = () => { if (asked !== null && !running.size && !looks) { page.drop(asked); asked = null; say(); } };
  /** Everything stands on its newest reading. */
  const land = () => { const all = [...running]; running.clear(); rest(); for (const m of all) m.draw(1); };
  const finish = () => { looks = 0; after = -1; land(); };
  const next = () => { if (asked === null && (running.size || looks)) asked = page.ask(frame); };
  function frame(now: number) {
    asked = null;
    if (!seen()) return finish();
    if (++after === 0) first = now;
    last = now;
    if (looks) looks--;
    // A movement that goes on without a pause is told of all the same.
    if (after > 0 && now - first >= 1000) { say(); after = 0; first = now; }
    if (running.size && !moves()) land();
    const due = now - drawn >= BETWEEN;
    if (due && running.size) drawn = now;
    for (const m of [...running]) {
      m.began ??= now;
      if (!due) continue;
      const way = Math.min(1, (now - m.began) / m.ms);
      if (way >= 1) running.delete(m);
      if (way > 0) m.draw(way);
    }
    if (!running.size && !looks) say();
    next();
  }
  page.onHidden(() => { if (page.hidden()) finish(); });
  return {
    moves,
    run(draw, ms = GLIDE) {
      if (!moves()) { draw(1); return () => {}; }
      const m: Movement = { draw, ms, began: null };
      running.add(m);
      next();
      return () => { running.delete(m); rest(); };
    },
    stands: ladder.stands,
    look() {
      const now = page.now?.() ?? 0;
      // Once something stands, the next step is decided by the same look.
      if (!seen() || now - looked < LOOK || ladder.step() === LADDER.length || !(ladder.step() > 0 || page.moving?.())) return;
      looked = now;
      looks = FEW;
      next();
    },
  };
}

/** A finger moves more often than the page is drawn: only the last of its moves in a frame is drawn. `drop` forgets the one that waits. */
export function onceAFrame(page: Pick<ClockPage, 'ask' | 'drop'> = { ask: (frame) => requestAnimationFrame(frame), drop: (id) => cancelAnimationFrame(id) }) {
  let newest = () => {}, asked: number | null = null;
  return {
    draw(what: () => void) {
      newest = what;
      asked ??= page.ask(() => { asked = null; newest(); });
    },
    drop() {
      if (asked !== null) page.drop(asked);
      asked = null;
    },
  };
}

/** Still mode: the switch, Windows' own setting and the tablet all set it on the root. */
export const isStill = () => document.documentElement.getAttribute('data-wl-motion') === 'still';
/** The page is shown and in front, by what it knows itself: the window is on the screen and has the keyboard. */
export const isFront = () => !document.hidden && document.hasFocus();
/** Calls when that may have changed. */
export function onFront(changed: () => void) {
  window.addEventListener('focus', changed);
  window.addEventListener('blur', changed);
  document.addEventListener('visibilitychange', changed);
  return () => {
    window.removeEventListener('focus', changed);
    window.removeEventListener('blur', changed);
    document.removeEventListener('visibilitychange', changed);
  };
}
/** What a style repeats, goes in steps of this many milliseconds, or of a few of them. */
const TICK = 1000 / FRAMES;
/** Puts all that repeats into the same steps, each by less than one of them: two that began at another moment would be drawn twice as often. */
export function inStep() {
  for (const a of document.getAnimations?.() ?? []) {
    if (a.playState !== 'running' || typeof a.startTime !== 'number' || a.effect?.getComputedTiming().iterations !== Infinity) continue;
    const at = Math.round(a.startTime / TICK) * TICK;
    if (Math.abs(at - a.startTime) > 0.01) a.startTime = at;
  }
}

/** The ladder and the clock of this page. */
export const ladder: Ladder = makeLadder();
export const lineClock: LineClock = makeClock({
  ask: (frame) => requestAnimationFrame(frame),
  drop: (id) => cancelAnimationFrame(id),
  hidden: () => document.hidden,
  still: isStill,
  moving: () => document.querySelector('[data-move="on"]:not([data-held]), [data-work="on"]') !== null,
  now: () => performance.now(),
  onHidden: (changed) => document.addEventListener('visibilitychange', changed),
}, ladder);
