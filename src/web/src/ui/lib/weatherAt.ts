// Where the reported weather is drawn. It is quiet, and words lie on it, so it can't be drawn lighter: over a picture the ground there stays a little darker (fade.ts).

/** A place on the page, in pixels from the corner of the sky behind it. */
export interface Box { left: number; top: number; right: number; bottom: number }
/** The clouds drift by 3 % of their drawing, and a place is told of in whole steps: a line that moves by a pixel changes nothing. */
const DRIFT = 16, STEP = 16;
const drawn = new Set<Element>(), told = new Set<() => void>();
let asked = false;
/** Whatever changes at the same time is told once, before the next picture of the page. */
const tell = () => {
  if (asked) return;
  asked = true;
  queueMicrotask(() => { asked = false; for (const say of told) say(); });
};
/** A drawing of the weather is on the page, or stands at another place. Gives what takes it away. */
export function weatherShown(drawing: Element): () => void {
  drawn.add(drawing);
  tell();
  return () => { drawn.delete(drawing); tell(); };
}
export function onWeather(say: () => void): () => void {
  told.add(say);
  return () => { told.delete(say); };
}
/** Every place where weather is drawn, or comes to when the page is scrolled: so scrolling draws nothing anew. */
export function weatherBoxes(ground: Element): Box[] {
  const from = ground.getBoundingClientRect(), down = (v: number) => Math.floor(v / STEP) * STEP, up = (v: number) => Math.ceil(v / STEP) * STEP;
  return [...drawn].flatMap((drawing) => {
    const parts = [...drawing.children].map((part) => part.getBoundingClientRect()).filter((r) => r.width > 0 && r.height > 0);
    if (!parts.length) return [];
    let before = 0, after = 0;
    for (let at = drawing.parentElement; at; at = at.parentElement) if (at.scrollHeight > at.clientHeight && /auto|scroll/.test(getComputedStyle(at).overflowY)) { before += at.scrollHeight - at.clientHeight - at.scrollTop; after += at.scrollTop; }
    const least = (side: 'left' | 'top') => Math.min(...parts.map((r) => r[side])) - from[side], most = (side: 'right' | 'bottom', of: 'left' | 'top') => Math.max(...parts.map((r) => r[side])) - from[of];
    return [{ left: down(least('left') - DRIFT), top: down(least('top') - DRIFT - before), right: up(most('right', 'left') + DRIFT), bottom: up(most('bottom', 'top') + DRIFT + after) }];
  });
}
