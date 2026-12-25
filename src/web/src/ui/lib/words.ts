// Where the page has something to read, and when that changes. A picture behind the page is kept faint there (lib/fade.ts).
// Nothing is asked for while nothing changes; a change is measured once in its frame, after the page has been laid out and before it is drawn.

export interface Area { left: number; top: number; right: number; bottom: number }

/** What is only heard; the drawn sky, stars and weather, which have no words of their own; and what runs along the line or around the aircraft, which count themselves. */
const UNSEEN = ['.wl-said', '.wl-app-shell__pictures', '.wl-sun-mark__stars', '.wl-conditions', '.wl-line-activity__dot', '.wl-line-activity__ring', 'defs', 'style', 'script', 'template'].join();
/** The one drawing as wide as the page. It is taken part by part; any other drawing counts whole. */
const LINE = '.wl-line', ALONG = ['.wl-line__path', '.wl-stretch__path', '.wl-line-activity__route'].join(), WHOLE = ['text', '.wl-aircraft'].join(), DRIFTS = '.wl-wind-arrow';
/** What draws by itself: what stands in it is no text of the page. */
const DRAWN = /^(svg|canvas|img|input|textarea|select|video)$/i;
/** So far apart are the points a long line is taken by. */
const STEP = 12;
/** What stands on the line glides from one reading to the next. It has so much more room around it, and as long as nothing has moved by more it is not measured again. */
const GLIDE = 8, NEAR = 6;
/** A sign may turn. It has the room that one of 24 or of 36 pixels takes when it does, so that it stands the same at every moment. */
const TURNS = [34, 51];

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
  const near = ({ left, top, right, bottom }: Area, room: Room) => { if (right > left || bottom > top) add({ left: left - GLIDE, top: top - GLIDE, right: right + GLIDE, bottom: bottom + GLIDE }, room); };
  const along = (path: SVGPathElement, room: Room) => {
    const from = path.ownerSVGElement!.getBoundingClientRect(), points = pointsOf(path);
    for (let i = 1; i < points.length; i++) {
      const [[ax, ay], [bx, by]] = [points[i - 1], points[i]];
      near({ left: from.left + Math.min(ax, bx), top: from.top + Math.min(ay, by), right: from.left + Math.max(ax, bx), bottom: from.top + Math.max(ay, by) }, room);
    }
  };
  const line = (at: Element, room: Room) => {
    for (const part of at.children) {
      if (part.matches(UNSEEN)) continue;
      if (part.matches(ALONG)) along(part as SVGPathElement, room);
      else if (part.matches(DRIFTS)) {
        // What it holds goes to and fro: its place is the one it was given.
        const [x, y, width, height] = ['x', 'y', 'width', 'height'].map((name) => Number(part.getAttribute(name))), from = (part as SVGElement).ownerSVGElement!.getBoundingClientRect();
        near({ left: from.left + x, top: from.top + y, right: from.left + x + width, bottom: from.top + y + height }, room);
      } else if (part.tagName === 'g' && !part.matches(WHOLE)) line(part, room);
      else near(part.getBoundingClientRect(), room);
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
  const sign = (at: DOMRect, room: Room) => {
    const turns = TURNS.find((most) => at.width <= most && at.height <= most);
    if (!at.width || !at.height || !turns) return add(at, room);
    const x = (at.left + at.right) / 2, y = (at.top + at.bottom) / 2, half = turns / 2;
    add({ left: x - half, top: y - half, right: x + half, bottom: y + half }, room);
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
        else if (DRAWN.test(at.tagName) || !at.firstChild) sign(at.getBoundingClientRect(), room);
        else walk(at, roomIn(at, room));
      }
    }
  };
  walk(root, { cut: root.getBoundingClientRect(), up: 0, down: 0, left: 0, right: 0 });
  return found;
}

/** Where the parts of the line stand. */
const standing = (root: Element) => [...root.querySelectorAll(`${LINE} > *`)].filter((part) => !part.matches(UNSEEN)).map((part) => part.getBoundingClientRect());
const moved = (was: DOMRect[], now: DOMRect[]) => was.length !== now.length || now.some((at, i) => (['left', 'top', 'right', 'bottom'] as const).some((side) => Math.abs(at[side] - was[i][side]) > NEAR));

/**
 * Calls `changed` when what stands in `root` may stand elsewhere: when the page is opened, after any change of it, when a typeface has come, and when the
 * window is another size. The browser's own observer of sizes tells it: once in a frame, laid out already, and before anything is drawn. What `beside`
 * holds is not looked at. The answer ends it.
 */
export function watchWords(root: Element, beside: Element, changed: () => void): () => void {
  /** `glides`: since the last look nothing but the drawing of the line has changed. */
  let asked = false, late = false, glides = false, size = '', stood: DOMRect[] = [];
  const look = () => {
    const { width, height } = beside.getBoundingClientRect(), now = `${width} ${height}`, places = standing(root), small = glides && now === size && !moved(stood, places);
    asked = glides = false;
    if (small) return;
    [size, stood] = [now, places];
    changed();
  };
  const sizes = new ResizeObserver(() => {
    // A part of the page that is another size too may draw itself anew after this, still in this frame. The browser would tell of that only in the next one.
    late = true;
    setTimeout(() => { late = false; }, 0);
    look();
  });
  sizes.observe(beside);
  const ask = (gliding = false) => {
    glides = gliding && (glides || !asked);
    if (asked) return;
    if (late) return look();
    asked = true;
    // Looked at anew, it is told of in this frame, whatever its size.
    sizes.unobserve(beside);
    sizes.observe(beside);
  };
  const changes = new MutationObserver((all) => {
    const own = all.filter((one) => !beside.contains(one.target));
    if (own.length) ask(own.every((one) => one.type === 'attributes' && (one.target as Element).closest(LINE) !== null));
  });
  changes.observe(root, { subtree: true, childList: true, characterData: true, attributes: true });
  const typeface = () => ask();
  document.fonts?.addEventListener('loadingdone', typeface);
  return () => {
    sizes.disconnect();
    changes.disconnect();
    document.fonts?.removeEventListener('loadingdone', typeface);
  };
}
