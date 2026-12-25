// The one clock for movement, and the only file that may ask the browser for frames: they cost the sim. It asks only while
// something is on its way. Hidden, in still mode and when nothing changed it asks for none.

/** What the clock needs of the page; a test gives its own. */
export interface ClockPage {
  ask: (frame: (now: number) => void) => number;
  drop: (id: number) => void;
  hidden: () => boolean;
  still: () => boolean;
  /** Calls when the page is hidden or shown again. */
  onHidden: (changed: () => void) => void;
}
interface Movement { draw: (way: number) => void; ms: number; began: number | null }
export interface LineClock {
  /** False where a change is drawn at once. */
  moves: () => boolean;
  /** Draws from 0 to 1 and ends with exactly 1. Hidden or still: 1 at once, and nothing more. The answer stops it where it is. */
  run: (draw: (way: number) => void, ms?: number) => () => void;
}

/** As --wl-motion-long. */
export const GLIDE = 420;

export function makeClock(page: ClockPage): LineClock {
  const running = new Set<Movement>();
  let asked: number | null = null;
  const moves = () => !page.hidden() && !page.still();
  const rest = () => { if (asked !== null && !running.size) { page.drop(asked); asked = null; } };
  /** Everything stands on its newest reading. */
  const finish = () => {
    const all = [...running];
    running.clear();
    rest();
    for (const m of all) m.draw(1);
  };
  const next = () => { if (asked === null && running.size) asked = page.ask(frame); };
  function frame(now: number) {
    asked = null;
    if (!moves()) return finish();
    for (const m of [...running]) {
      m.began ??= now;
      const way = Math.min(1, (now - m.began) / m.ms);
      if (way >= 1) running.delete(m);
      if (way > 0) m.draw(way);
    }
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
/** The clock of this page. */
export const lineClock: LineClock = makeClock({
  ask: (frame) => requestAnimationFrame(frame),
  drop: (id) => cancelAnimationFrame(id),
  hidden: () => document.hidden,
  still: isStill,
  onHidden: (changed) => document.addEventListener('visibilitychange', changed),
});
