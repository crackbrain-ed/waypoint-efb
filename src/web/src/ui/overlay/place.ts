// Where a panel goes beside what opened it, and how high it may be. It never leaves the window, and never covers a caution.

/** Never nearer than this to the window's edge, in px. */
export const EDGE = 8;
/** Between the panel and what it stands beside. */
export const GAP = 4;
/** With less room than this beside its opener a panel lies over it. */
const LEAST = 160;

export interface Rect { top: number; left: number; right: number; bottom: number }
export interface Size { width: number; height: number }
interface Room { from: number; to: number }
const high = (r: Room) => r.to - r.from;

/** The rooms that are left of one when some of it must stay in sight. */
const less = (rooms: Room[], keep: Rect[]) => keep.reduce((left, k) => left.flatMap((r) => (k.bottom <= r.from || k.top >= r.to ? [r] : [{ from: r.from, to: k.top - GAP }, { from: k.bottom + GAP, to: r.to }])), rooms);

/**
 * Under the opener with left edges in line; past a caution there; over the opener. The first place with room for all of it, else the
 * highest one, in which it scrolls. `height` is the most it may have.
 */
export function place(opener: Rect, box: Size, view: Size, cautions: Rect[] = []): { left: number; top: number; height: number } {
  const left = Math.max(EDGE, Math.min(opener.left, view.width - EDGE - box.width)), across = cautions.filter((k) => k.right > left && k.left < left + box.width);
  const under = less([{ from: Math.max(EDGE, opener.bottom + GAP), to: view.height - EDGE }], across), over = less([{ from: EDGE, to: Math.min(opener.top - GAP, view.height - EDGE) }], across).reverse();
  const tallest = (rooms: Room[]) => rooms.reduce((best, r) => (high(r) > high(best) ? r : best));
  const beside = [...under, ...over];
  let room = beside.find((r) => high(r) >= box.height) ?? tallest(beside);
  if (high(room) < Math.min(LEAST, box.height)) room = tallest(less([{ from: EDGE, to: view.height - EDGE }], across));
  const height = Math.max(0, high(room)), top = over.includes(room) ? room.to - Math.min(box.height, height) : room.from;
  return { left: Math.round(left), top: Math.round(top), height: Math.floor(height) };
}

/** What a phone's keyboard makes smaller. The tablet's browser has none. */
const inSight = () => (__TABLET__ ? undefined : window.visualViewport);

/** Tells when the window or what of it is in sight gets another size. Gives what ends that. */
export function onSize(told: () => void): () => void {
  const seen = inSight();
  window.addEventListener('resize', told);
  seen?.addEventListener('resize', told);
  return () => {
    window.removeEventListener('resize', told);
    seen?.removeEventListener('resize', told);
  };
}

/** What of the window is in sight: less than all of it while a phone's keyboard is up. */
export function viewNow(): Size & { under: number } {
  const root = document.documentElement, whole = root.clientHeight || window.innerHeight, seen = inSight();
  const height = seen ? Math.min(whole, Math.round(seen.offsetTop + seen.height)) : whole;
  return { width: root.clientWidth, height, under: whole - height };
}

/** The cautions and failures the page says just now; not those of the panel itself. */
export const cautions = (panel?: Element): Rect[] => [...document.querySelectorAll('.wl-sentence[data-tone="caution"] .wl-sentence__words, .wl-sentence[data-tone="failed"] .wl-sentence__words')]
  .filter((e) => !panel?.contains(e)).map((e) => e.getBoundingClientRect()).filter((r) => r.bottom > r.top);

/** Measures and places a panel. What was scrolled in it stays where it was. */
export function put(box: HTMLElement, opener: Element) {
  const lists = [box, ...box.querySelectorAll('[data-scroll]')].map((e) => ({ e, at: e.scrollTop })), view = viewNow();
  box.style.maxHeight = '';
  const at = place(opener.getBoundingClientRect(), { width: box.offsetWidth, height: box.offsetHeight }, view, cautions(box));
  box.style.left = `${at.left}px`;
  box.style.top = `${at.top}px`;
  box.style.maxHeight = `${at.height}px`;
  for (const { e, at: was } of lists) if (e.scrollTop !== was) e.scrollTop = was;
}

/** A sheet stands on the lower edge, over a phone's keyboard, and ends under a caution where there is room for both. Then the page is not dimmed, so that the caution can be read. */
export function putSheet(box: HTMLElement, scrim: HTMLElement) {
  const { height, under } = viewNow(), from = Math.max(0, ...cautions(box).filter((k) => k.top < height).map((k) => k.bottom + GAP)), room = Math.floor(height - from), both = from > 0 && room >= LEAST;
  scrim.style.background = both ? 'none' : '';
  box.style.bottom = under ? `${under}px` : '';
  box.style.maxHeight = both ? `${Math.min(room, Math.floor(height * 0.8))}px` : under ? `${Math.floor(height * 0.8)}px` : '';
}
