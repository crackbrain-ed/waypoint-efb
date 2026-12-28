// After a press what stands on a page goes to its new place, what opens, opens downwards, and the marks of a drawing go to their new values. The page
// itself is the new one from the first moment: only its looks come after, so words, focus and a press never wait.
import { useEffect, useLayoutEffect, useRef, useState, type RefObject } from 'react';
import { GLIDE, lineClock } from '../line/lineClock.ts';

/** An answer that comes later than this after its press is drawn at once, in milliseconds. */
const LATE = 2000;
/** With more marks than this a drawing stands at its new values at once. */
const MARKS = 400;
/** Less than this along a line is not flown, it is a step. */
const LITTLE = 2;
/** What is drawn outside of its own place, as a focus ring, is not cut while the rest opens. */
const AROUND = 24;
const LEAD = 'wl-lead-value', HOLDS = /^(DIV|SECTION|UL|OL|LI|DL|TABLE|TBODY)$/, INLINE = /^(SPAN|B|A|I)$/;
/** These draw their own movement, or none. */
const movesItself = (mark: Node) => !!(mark as Element).closest?.('[data-aircraft], .wl-wind-stream, .wl-wind-round, .wl-globe__sight, .wl-wind-rose__aircraft ~ .wl-runway-view__across');
const liesOver = (one: Element) => one.matches('[popover], dialog, .wl-said');
const eased = (way: number) => 1 - (1 - way) ** 3;

/** What a mark of a drawing is made of: its numbers, and all else of it. */
interface Shape { form: string; n: readonly number[] }
const NUMBERS = /-?\d*\.?\d+(?:e-?\d+)?/g, SIZES: Record<string, readonly string[]> = { circle: ['cx', 'cy', 'r'], rect: ['x', 'y', 'width', 'height'] };
function shapeOf(mark: Element): Shape | null {
  const sizes = SIZES[mark.tagName], d = mark.getAttribute('d') ?? '', n = sizes ? sizes.map((name) => Number(mark.getAttribute(name) ?? 0)) : (d.match(NUMBERS) ?? []).map(Number);
  return n.some(Number.isNaN) ? null : { form: sizes ? '' : d.replace(NUMBERS, '#'), n };
}
function shape(mark: SVGElement, { form, n }: Shape) {
  let i = 0;
  if (form) mark.style.setProperty('d', `path("${form.replace(/#/g, () => ` ${+n[i++].toFixed(2)}`)}")`);
  else SIZES[mark.tagName].forEach((name, at) => mark.style.setProperty(name, `${+n[at].toFixed(2)}px`));
}
const along = (from: Shape, to: Shape, left: number): Shape => ({ form: to.form, n: to.n.map((v, i) => v + (from.n[i] - v) * left) });

interface Place { top: number; bottom: number; text?: string | null; /** What it holds, where that was looked at. */ held?: readonly Element[] }
interface Stand { at: number; places: Map<Element, Place>; marks: Map<SVGElement, Shape>; charts: Set<Element> }
/** Where a page stands, without what is still on its way. `slides`: by how far that is. */
function standing(page: HTMLElement, at: number, slides: ReadonlyMap<Element, number>): Stand {
  const places = new Map<Element, Place>(), marks = new Map<SVGElement, Shape>(), charts = new Set<Element>(), high = window.innerHeight;
  const look = (one: Element, by: number) => {
    const box = one.getBoundingClientRect(), off = by + (slides.get(one) ?? 0), place: Place = { top: box.top - off, bottom: box.bottom - off };
    if (!box.height || liesOver(one)) return;
    places.set(one, place);
    if (one.classList.contains(LEAD)) place.text = one.textContent;
    if (box.bottom < 0 || box.top > high) return;
    if (HOLDS.test(one.tagName) && one.childElementCount && ![...one.childNodes].some((n) => (n.nodeType === 3 && n.nodeValue!.trim()) || INLINE.test(n.nodeName))) {
      place.held = [...one.children];
      for (const inner of place.held) look(inner, off);
    }
  };
  for (const one of page.children) look(one, 0);
  for (const chart of page.querySelectorAll('svg.wl-chart')) {
    const box = chart.getBoundingClientRect();
    if (box.bottom < 0 || box.top > high) continue;
    const all = [...chart.querySelectorAll<SVGElement>('circle, rect, path')];
    if (all.length > MARKS) continue;
    charts.add(chart);
    for (const mark of all) { const now = movesItself(mark) ? null : shapeOf(mark); if (now) marks.set(mark, now); }
  }
  return { at, places, marks, charts };
}

/** So much is still to open, and so much of what opens with it lies under it. */
interface Opening { far: number; under: number }
/** What is on its way, each by how far it was off when it began. `left` goes from 1 to 0. */
interface Way { slides: Map<Element, number>; opens: Map<Element, Opening>; marks: Map<SVGElement, [from: Shape, to: Shape]>; fades: Set<Element>; left: number }
const none = (): Way => ({ slides: new Map(), opens: new Map(), marks: new Map(), fades: new Set(), left: 0 });
const styleOf = (one: Element) => (one as HTMLElement).style;

/** From what stood there to what stands there now. */
function wayOf(page: HTMLElement, was: Stand, before: Way, own: boolean, now: Stand): Way | null {
  const way = { ...none(), left: 1 }, high = window.innerHeight, off = (top: number, bottom: number) => bottom < 0 || top > high;
  if (![...page.children].some((one) => was.places.has(one))) return null;
  const opens = (all: readonly Element[], far: number) => {
    const end = now.places.get(all.at(-1)!)!.bottom;
    for (const one of all) { const place = now.places.get(one)!; if (!off(place.top, place.bottom) && far > end - place.bottom) way.opens.set(one, { far, under: end - place.bottom }); }
  };
  const near = (far: number) => (Math.abs(far) > high ? 0 : far);
  const slide = (one: Element, far: number) => { const place = now.places.get(one)!; if (Math.abs(far) >= 1 && !(off(place.top, place.bottom) && off(place.top + far, place.bottom + far))) way.slides.set(one, far); };
  /** How far a thing was off, where all in it was off by the same; null where its parts go by themselves, and undefined where it has no place. `shut`: it lies in what opens. */
  const go = (one: Element, by: number, shut: boolean): number | null | undefined => {
    const place = now.places.get(one), old = was.places.get(one)!;
    if (!place) return undefined;
    const slid = by + (before.slides.get(one) ?? 0) * before.left, top = old.top + slid, far = near(top - place.top);
    if (off(place.top, place.bottom) && off(top, old.bottom + slid)) return far;
    const still = before.opens.get(one), grown = place.bottom - place.top - (old.bottom - old.top), on = !!still && still.far * before.left > still.under;
    if (on && !shut) way.opens.set(one, { far: still.far * before.left + grown, under: still.under });
    shut ||= on;
    if (place.text !== undefined && place.text !== old.text) way.fades.add(one);
    if (!old.held || !place.held) { if (grown > 1 && !shut) opens([one], grown); return far; }
    // What stands in the place of something that went opens only as far as the place has grown.
    const lost = old.held.some((inner) => !inner.isConnected && !inner.classList.contains(LEAD)), fars: [Element, number | null][] = [];
    // What is new hangs on what stands over it.
    let fresh: Element[] = [], over = 0;
    const end = () => { if (fresh.length && !shut) { const room = now.places.get(fresh.at(-1)!)!.bottom - now.places.get(fresh[0])!.top; opens(fresh, lost ? Math.max(0, Math.min(grown, room)) : room); } fresh = []; };
    for (const inner of place.held) {
      if (!now.places.has(inner)) continue;
      if (!was.places.has(inner)) { fars.push([inner, null]); slide(inner, over); if (inner.classList.contains(LEAD)) way.fades.add(inner); else fresh.push(inner); continue; }
      end();
      const its = go(inner, slid, shut);
      if (its === undefined) continue;
      fars.push([inner, its]);
      over = near(was.places.get(inner)!.bottom + slid + (before.slides.get(inner) ?? 0) * before.left - now.places.get(inner)!.bottom);
    }
    end();
    if (!fars.length) return far;
    if (fars.every(([, its]) => its !== null && Math.abs(its - fars[0][1]!) < 1)) return fars[0][1];
    for (const [inner, its] of fars) if (its !== null) slide(inner, its);
    return null;
  };
  for (const one of page.children) if (was.places.has(one)) slide(one, go(one, 0, false) ?? 0);
  for (const chart of now.charts) {
    if (!was.charts.has(chart)) continue;
    const fresh: SVGElement[] = [];
    let moved = own;
    for (const mark of chart.querySelectorAll<SVGElement>('circle, rect, path')) {
      const to = now.marks.get(mark), old = was.marks.get(mark), on = before.marks.get(mark), from = on ? along(on[0], on[1], before.left) : old;
      if (!to) continue;
      if (!from || from.form !== to.form || from.n.length !== to.n.length) fresh.push(mark);
      else if (from.n.some((v, i) => Math.abs(v - to.n[i]) >= 0.5)) { way.marks.set(mark, [from, to]); moved = true; }
    }
    if (moved) for (const mark of fresh) way.fades.add(mark);
  }
  return way.slides.size + way.opens.size + way.marks.size + way.fades.size ? way : null;
}

function draw({ slides, opens, marks, fades, left }: Way) {
  for (const [one, far] of slides) styleOf(one).transform = `translateY(${+(far * left).toFixed(2)}px)`;
  for (const [one, { far, under }] of opens) styleOf(one).clipPath = [`inset(${-AROUND}px`, `${-AROUND}px`, `${left ? +Math.max(0, far * left - under).toFixed(2) : -AROUND}px)`].join(' ');
  for (const [mark, [from, to]] of marks) shape(mark, along(from, to, left));
  for (const one of fades) styleOf(one).opacity = `${+(1 - left).toFixed(3)}`;
}
function clear({ slides, opens, marks, fades }: Way) {
  const undo = (all: Iterable<Element>, ...names: string[]) => { for (const one of all) { for (const name of names) styleOf(one).removeProperty(name); if (!one.getAttribute('style')) one.removeAttribute('style'); } };
  undo(slides.keys(), 'transform');
  undo(opens.keys(), 'clip-path');
  undo(marks.keys(), 'd', ...SIZES.circle, ...SIZES.rect);
  undo(fades, 'opacity');
}

/** The pilot's own press is drawn now. The page that comes of it later, by an answer, is no longer it. */
let pressing = false;
/** A finger or the mouse goes along something: what it moves follows at once. */
let dragging = false;

/** Lets the page in this place glide after each press in it. */
export function useGlides(place: RefObject<HTMLElement | null>): void {
  useEffect(() => {
    if (__TABLET__) return;
    const page = place.current!, main = page.closest('main');
    let stood: Stand | null = null, way = none(), until = 0, own = false, seen = 0, stop = () => {}, timer = 0;
    const at = () => main?.scrollTop ?? 0;
    const land = () => { stop(); stop = () => {}; clear(way); way = none(); };
    const rest = () => { land(); stood = null; watch.disconnect(); };
    const run = () => { const from = way.left; stop = lineClock.run((to) => { way.left = from * (1 - eased(to)); if (to < 1) draw(way); else land(); }, GLIDE); };
    const changed = (all: readonly MutationRecord[]) => {
      if (!stood || all.every(({ target }) => movesItself(target))) return;
      if (dragging || performance.now() > until || !lineClock.moves()) return rest();
      stop();
      clear(way);
      const was = stood, now = standing(page, at(), new Map());
      // The pilot has scrolled since.
      for (const one of was.places.values()) { one.top += was.at - seen; one.bottom += was.at - seen; }
      const next = wayOf(page, was, way, own, now);
      [stood, seen, way] = [now, now.at, next ?? none()];
      own = false;
      if (!next) return;
      draw(way);
      run();
    };
    const watch = new MutationObserver(changed);
    const begin = () => {
      if (!lineClock.moves()) return rest();
      seen = at();
      stood = standing(page, seen, new Map([...way.slides].map(([one, far]) => [one, far * way.left])));
      until = performance.now() + LATE;
      own = pressing = true;
      window.clearTimeout(timer);
      timer = window.setTimeout(() => { own = pressing = false; });
      watch.observe(page, { childList: true, subtree: true, characterData: true, attributes: true, attributeFilter: ['cx', 'cy', 'r', 'd', 'x', 'y', 'width', 'height'] });
    };
    // Between the way down and the way up of a press nothing moves away from under it.
    const down = (e: PointerEvent) => { dragging = false; if ((e.target as Element).closest('[role="slider"]')) begin(); else stop(); };
    const up = () => { if (way.left) { stop(); run(); } };
    const move = (e: PointerEvent) => { if (e.buttons) dragging = true; };
    const key = (e: KeyboardEvent) => { dragging = false; if (e.key !== 'Enter' && e.key !== ' ') rest(); };
    const scrolled = () => { seen = at(); };
    const early = { capture: true, passive: true };
    const heard: [EventTarget, string, (e: never) => void][] = [[page, 'click', begin], [page, 'pointerdown', down], [page, 'pointermove', move], [page, 'keydown', key], ...(main ? [[main, 'scroll', scrolled] as [EventTarget, string, () => void]] : [])];
    for (const [on, name, what] of heard) on.addEventListener(name, what as EventListener, early);
    for (const name of ['pointerup', 'pointercancel']) window.addEventListener(name, up, early);
    window.addEventListener('resize', rest, early);
    return () => {
      for (const [on, name, what] of heard) on.removeEventListener(name, what as EventListener, true);
      for (const name of ['pointerup', 'pointercancel']) window.removeEventListener(name, up, true);
      window.removeEventListener('resize', rest, true);
      window.clearTimeout(timer);
      rest();
    };
  }, [place]);
}

/** A place on a line that goes to a new one after a press, and is there at once after anything else. */
export function useGliding(to: number): number {
  if (__TABLET__) return to;
  const [, show] = useState(to), now = useRef(to), aim = useRef(to), goes = useRef(false);
  if (aim.current !== to) {
    aim.current = to;
    goes.current = pressing && !dragging && lineClock.moves() && Math.abs(to - now.current) > LITTLE;
    if (!goes.current) now.current = to;
  }
  useLayoutEffect(() => {
    if (!goes.current) return;
    const from = now.current;
    return lineClock.run((way) => { now.current = from + (to - from) * eased(way); if (way === 1) goes.current = false; show(now.current); });
  }, [to]);
  return goes.current ? now.current : to;
}
