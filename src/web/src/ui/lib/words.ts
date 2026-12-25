// Where the page has something to read, and when that changes. A picture behind the page is kept faint there (lib/fade.ts).
// Nothing is asked for while nothing changes; a change is measured once in its frame, after the page has been laid out and before it is drawn.

export interface Area { left: number; top: number; right: number; bottom: number }

/** Only heard, never seen; the drawn sky, stars and weather, which have no words of their own; and all of them the walk leaves out. */
const UNSEEN = '.wl-said, .wl-app-shell__pictures, .wl-sun-mark__stars, .wl-conditions, defs, style, script, template';
/** The one drawing as wide as the page. It is taken part by part; any other drawing counts whole. */
const LINE = '.wl-line', ALONG = '.wl-line__path, .wl-stretch__path, .wl-line-activity__route', WHOLE = 'text, .wl-aircraft';
/** What draws by itself: what stands in it is no text of the page. */
const DRAWN = /^(svg|canvas|img|input|textarea|select|video)$/i;
/** So far apart are the points a long line is taken by. */
const STEP = 12;

/** How far something can be moved by scrolling, and what cuts it off. */
interface Room { cut: Area; up: number; down: number; left: number; right: number }

/** The points along a path of the line, in its own drawing. A path is worked out once for as long as it stays the same. */
const ways = new WeakMap<Element, { d: string; points: [number, number][] }>();
function pointsOf(path: SVGPathElement): [number, number][] {
  const d = path.getAttribute('d') ?? '', had = ways.get(path);
  if (had?.d === d) return had.points;
  const points: [number, number][] = [];
  if (/^[ML\d\s.,-]*$/.test(d)) for (const [, x, y] of d.matchAll(/(-?[\d.]+)[\s,]+(-?[\d.]+)/g)) points.push([Number(x), Number(y)]);
  else for (let at = 0, long = path.getTotalLength(); at <= long; at += STEP) { const { x, y } = path.getPointAtLength(at); points.push([x, y]); }
  ways.set(path, { d, points });
  return points;
}

/**
 * The places of all there is to read in `root`: words, signs, fields, and the line with what stands on it. What scrolls counts at every place it can be
 * scrolled to, so that scrolling changes nothing and is never ahead of what was measured.
 */
export function wordsIn(root: Element, beside: Element): Area[] {
  const found: Area[] = [], range = document.createRange();
  const add = ({ left, top, right, bottom }: Area, { cut, ...by }: Room) => {
    if (right <= left || bottom <= top) return;
    const at = { left: Math.max(cut.left, left - by.left), top: Math.max(cut.top, top - by.up), right: Math.min(cut.right, right + by.right), bottom: Math.min(cut.bottom, bottom + by.down) };
    if (at.right > at.left && at.bottom > at.top) found.push(at);
  };
  const along = (path: SVGPathElement, room: Room) => {
    const from = path.ownerSVGElement!.getBoundingClientRect(), points = pointsOf(path);
    for (let i = 1; i < points.length; i++) {
      const [[ax, ay], [bx, by]] = [points[i - 1], points[i]];
      add({ left: from.left + Math.min(ax, bx) - 1, top: from.top + Math.min(ay, by) - 1, right: from.left + Math.max(ax, bx) + 1, bottom: from.top + Math.max(ay, by) + 1 }, room);
    }
  };
  const line = (at: Element, room: Room) => {
    for (const part of at.children) {
      if (part.matches(UNSEEN)) continue;
      if (part.matches(ALONG)) along(part as SVGPathElement, room);
      else if (part.tagName === 'g' && !part.matches(WHOLE)) line(part, room);
      else add(part.getBoundingClientRect(), room);
    }
  };
  /** What an element gives to all in it: where it cuts it off, and how far it scrolls it. */
  const roomIn = (one: Element, room: Room): Room => {
    const wide = one.scrollWidth - one.clientWidth, high = one.scrollHeight - one.clientHeight;
    if (wide <= 1 && high <= 1) return room;
    const { overflowX, overflowY } = getComputedStyle(one), moves = (how: string) => how === 'auto' || how === 'scroll';
    if (overflowX === 'visible' && overflowY === 'visible') return room;
    const box = one.getBoundingClientRect(), { cut } = room, x = moves(overflowX) ? Math.max(0, wide) : 0, y = moves(overflowY) ? Math.max(0, high) : 0;
    return {
      cut: { left: Math.max(cut.left, box.left), top: Math.max(cut.top, box.top), right: Math.min(cut.right, box.right), bottom: Math.min(cut.bottom, box.bottom) },
      up: room.up + (y && y - one.scrollTop), down: room.down + (y && one.scrollTop), left: room.left + (x && x - one.scrollLeft), right: room.right + (x && one.scrollLeft),
    };
  };
  const walk = (one: Element, room: Room) => {
    for (const child of one.childNodes) {
      if (child.nodeType === 3) {
        if (!child.nodeValue!.trim()) continue;
        range.selectNodeContents(child);
        add(range.getBoundingClientRect(), room);
      } else if (child.nodeType === 1 && child !== beside) {
        const at = child as Element;
        if (at.matches(UNSEEN)) continue;
        if (at.matches(LINE)) line(at, room);
        // A part with nothing in it is a mark: a switch, a bar, a dot.
        else if (DRAWN.test(at.tagName) || !at.firstChild) add(at.getBoundingClientRect(), room);
        else walk(at, roomIn(at, room));
      }
    }
  };
  walk(root, { cut: root.getBoundingClientRect(), up: 0, down: 0, left: 0, right: 0 });
  return found;
}

/**
 * Calls `changed` when what stands in `root` may stand elsewhere: when the page is opened, after any change of it, when a typeface has come, and when the
 * window is another size. The browser's own observer of sizes tells it: once in a frame, laid out already, and before anything is drawn. What `beside`
 * holds is not looked at. The answer ends it.
 */
export function watchWords(root: Element, beside: Element, changed: () => void): () => void {
  let asked = false;
  const sizes = new ResizeObserver(() => { asked = false; changed(); });
  sizes.observe(beside);
  const ask = () => {
    if (asked) return;
    asked = true;
    // Looked at anew, it is told of in this frame, whatever its size.
    sizes.unobserve(beside);
    sizes.observe(beside);
  };
  const changes = new MutationObserver((all) => { if (all.some((one) => !beside.contains(one.target))) ask(); });
  changes.observe(root, { subtree: true, childList: true, characterData: true, attributes: true });
  document.fonts?.addEventListener('loadingdone', ask);
  return () => {
    sizes.disconnect();
    changes.disconnect();
    document.fonts?.removeEventListener('loadingdone', ask);
  };
}
