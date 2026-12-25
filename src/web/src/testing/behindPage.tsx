// The page of scripts/behindWords.mjs: the scenes of the gallery over any picture, with the light the page itself measures and the limits it sets.
import { flushSync } from 'react-dom';
import { createRoot } from 'react-dom/client';
import '../../../../design-system/line/line.css';
import '../../../../design-system/line/icons.js';
import '../ui/gallery/gallery.css';
import { shippedWallpapers } from '../components/Wallpaper.tsx';
import { LINE_AHEAD, MOST_SHOWN, showLimit } from '../stage/behind.ts';
import { setTheme } from '../ui/base/theme.ts';
import { MOST_FADE_STEP, stepsOf } from '../ui/gallery/fadeStep.ts';
import { groundsOf } from '../ui/gallery/readable.ts';
import Away from '../ui/gallery/scenes/away.tsx';
import { OverPicture, pages } from '../ui/gallery/scenes/behind.tsx';
import { fadeOf, marksOf } from '../ui/lib/fade.ts';
import { wordsIn } from '../ui/lib/words.ts';
import { pictureLight } from '../wire/pictureLight.ts';

// More pages than the gallery keeps: a time away, and one with two questions at once.
Object.assign(pages, { away: () => <Away view="away" />, called: () => <Away view="called" />, asked: () => <Away view="asked" /> });
const root = createRoot(document.getElementById('gallery')!), pause = (ms: number) => new Promise((ok) => { setTimeout(ok, ms); });
let longest = 0, here = '';
/** The longest time anything held the page up while a picture was measured. */
async function lightOf(src: string) {
  let last = performance.now(), on = true;
  const beat = () => { const now = performance.now(); longest = Math.max(longest, now - last); last = now; if (on) setTimeout(beat, 0); };
  const image = new Image();
  image.src = src;
  await image.decode();
  longest = 0;
  last = performance.now();
  beat();
  const ends = await pictureLight(src, src);
  on = false;
  return ends;
}
/** What is asked of the browser for the fade: the places of words, and drawings. */
const asked = { places: 0, drawings: 0 };
const place = Range.prototype.getBoundingClientRect, put = CanvasRenderingContext2D.prototype.putImageData;
Range.prototype.getBoundingClientRect = function counted() { asked.places++; return place.call(this); };
CanvasRenderingContext2D.prototype.putImageData = function counted(this: CanvasRenderingContext2D, ...all: unknown[]) { asked.drawings++; (put as (...given: unknown[]) => void).apply(this, all); } as typeof put;
/** The end of the next frame: what was changed before it has been drawn. `then` runs in the frame itself, where the page's own movements are. */
const drawn = (then = () => {}) => new Promise<void>((ok) => { requestAnimationFrame(() => { then(); const after = new MessageChannel(); after.port1.onmessage = () => ok(); after.port2.postMessage(null); }); });
/** The least of the fade behind an element, 0 to 1 of what is behind words. */
function behindIt(one: Element, whole = false): number {
  const canvas = document.querySelector<HTMLCanvasElement>('.wl-sky-ground__fade')!, { width, height } = canvas, points = canvas.getContext('2d')!.getImageData(0, 0, width, height).data, x = width / innerWidth, y = height / innerHeight, words = document.createRange();
  words.selectNodeContents(one);
  const at = whole ? one.getBoundingClientRect() : place.call(words);
  let least = 255, most = 0;
  for (let i = 3; i < points.length; i += 4) most = Math.max(most, points[i]);
  for (let row = Math.max(0, Math.floor(at.top * y)); row < Math.min(height, at.bottom * y); row++) for (let col = Math.max(0, Math.floor(at.left * x)); col < Math.min(width, at.right * x); col++) least = Math.min(least, points[(row * width + col) * 4 + 3]);
  return least / most;
}
/** The least of the fade behind all there is to read now, 0 to 1. */
function behindAll(): number {
  const canvas = document.querySelector<HTMLCanvasElement>('.wl-sky-ground__fade');
  if (!canvas) return 1;
  const { width, height } = canvas, points = canvas.getContext('2d')!.getImageData(0, 0, width, height).data, x = width / innerWidth, y = height / innerHeight;
  let least = 255, most = 0;
  for (let i = 3; i < points.length; i += 4) most = Math.max(most, points[i]);
  for (const { left, top, right, bottom } of wordsIn(document.querySelector('.wl-app-shell')!, document.querySelector('.wl-sky-ground')!)) {
    for (let row = Math.max(0, Math.floor(top * y)); row < Math.min(height, bottom * y); row++) for (let col = Math.max(0, Math.floor(left * x)); col < Math.min(width, right * x); col++) least = Math.min(least, points[(row * width + col) * 4 + 3]);
  }
  return least / most;
}
/** The first frame of each new size of the window, a turned device among them. */
const turned: string[] = [];
let faded = false;
addEventListener('resize', () => { void drawn().then(() => { const at = behindAll(); if (faded && at < 0.99) turned.push(`turned to ${innerWidth}x${innerHeight}: only ${Math.round(at * 100)} % of the fade is behind the words in the first frame`); }); });
let putPage: (page: string) => void = () => {};
/** Changes the page as it goes on, and says what was wrong in the first frame after each change; and how much was asked for while nothing changed. */
async function changes(): Promise<string[]> {
  if (!document.querySelector('.wl-sky-ground__fade')) return [];
  const wrong: string[] = [], shell = document.querySelector('.wl-app-shell')!, main = document.querySelector<HTMLElement>('.wl-app-shell__stage, .wl-app-shell__page')!;
  const clear = (what: string, one: Element) => { const at = behindIt(one); if (at < 0.99) wrong.push(`${what}: only ${Math.round(at * 100)} % of the fade is behind it in the first frame`); };
  await pause(700);
  const count = () => ({ ...asked }), same = (what: string, was: typeof asked, most = 0) => { if (asked.places > was.places + most || asked.drawings > was.drawings + most) wrong.push(`${what}: ${asked.places - was.places} places and ${asked.drawings - was.drawings} drawings were asked for`); };
  let was = count();
  await pause(1500);
  same('nothing changed', was);
  // New words in the emptiest place, by a task and within the frame itself.
  const word = document.createElement('b');
  word.textContent = 'New';
  word.style.cssText = `position: absolute; left: ${Math.round(innerWidth * 0.06)}px; top: ${Math.round(innerHeight * 0.66)}px`;
  shell.append(word);
  await drawn();
  clear('new words', word);
  word.textContent = 'New words that have grown';
  await drawn();
  clear('a value that grew', word);
  word.style.left = `${Math.round(innerWidth * 0.5)}px`;
  await drawn();
  clear('words that moved', word);
  await drawn(() => { word.style.top = `${Math.round(innerHeight * 0.3)}px`; });
  clear('words moved within the frame', word);
  was = count();
  for (let i = 0; i < 20; i++) word.textContent = `Many changes ${i}`;
  await drawn();
  const once = asked.places - was.places;
  word.dataset.any = '';
  await drawn();
  if (once > asked.places - was.places - once + 5) wrong.push(`20 changes in one frame asked for ${once} places`);
  if (asked.drawings - was.drawings > 1) wrong.push(`what stood the same was drawn ${asked.drawings - was.drawings} times`);
  word.remove();
  await drawn();
  // The aircraft glides along the line, a little in each frame: it is never ahead of the fade, and the page is looked at only now and then.
  const plane = document.querySelector<SVGGElement>('.wl-line .wl-aircraft');
  if (plane) {
    const from = plane.getAttribute('transform')!;
    let least = 1;
    was = count();
    for (let i = 1; i <= 30; i++) {
      await drawn(() => plane.setAttribute('transform', `translate(${-i} ${-i * 2}) ${from}`));
      least = Math.min(least, behindIt(plane, true));
    }
    const looks = (asked.places - was.places) / Math.max(1, once);
    if (least < 0.99) wrong.push(`the aircraft that glides: only ${Math.round(least * 100)} % of the fade is behind it`);
    if (looks > 12) wrong.push(`the aircraft glided for 30 frames, and the page was looked at ${Math.round(looks)} times`);
    plane.setAttribute('transform', from);
    await drawn();
  }
  // Scrolled from end to end: nothing is asked for, and the words are never ahead of the fade.
  was = count();
  for (const share of [0.13, 0.5, 1, 0.31, 0]) {
    main.scrollTop = share * (main.scrollHeight - main.clientHeight);
    await drawn();
    for (const text of main.querySelectorAll('b, p, h2, h3, text')) {
      const at = text.getBoundingClientRect(), room = main.getBoundingClientRect();
      if (at.width && !text.closest('.wl-said') && at.top >= room.top && at.bottom <= room.bottom && at.left >= room.left && at.right <= room.right && !text.querySelector('*')) clear(`"${text.textContent}" scrolled to ${share}`, text);
    }
  }
  same('scrolled', was);
  main.scrollTop = 0;
  // Whatever opens on the page, and then another page in its place and back again.
  const all = (what: string) => { const at = behindAll(); if (at < 0.99) wrong.push(`${what}: only ${Math.round(at * 100)} % of the fade is behind all the words in the first frame`); };
  for (const opens of [...document.querySelectorAll<HTMLElement>('.wl-app-shell [aria-expanded="false"], .wl-app-shell summary')].slice(0, 3)) {
    opens.click();
    await drawn();
    all(`"${opens.textContent}" opened`);
    opens.click();
    await drawn();
    all(`"${opens.textContent}" closed`);
  }
  for (const other of Object.keys(pages).filter((name) => name !== here)) {
    putPage(other);
    await drawn();
    all(`${other} in its place`);
  }
  putPage(here);
  await drawn();
  all('back again');
  await pause(300);
  return wrong;
}
/** How long a look at the page takes, and the fade that is worked out where something stands elsewhere, in ms: the middle of 21. */
function cost(): [look: number, fade: number] {
  const shell = document.querySelector('.wl-app-shell')!, ground = document.querySelector('.wl-sky-ground')!, look = () => marksOf(wordsIn(shell, ground), innerWidth, innerHeight), marks = look();
  const middle = (what: () => unknown) => Array.from({ length: 21 }, () => { const from = performance.now(); what(); return performance.now() - from; }).sort((a, b) => a - b)[10];
  return [middle(look), middle(() => fadeOf(marks))];
}
window.behind = {
  changes, cost, moves: () => document.getAnimations().filter((a) => a.effect instanceof KeyframeEffect && a.effect.target?.closest('.wl-sky-ground')).length,
  pages: Object.keys(pages), shipped: shippedWallpapers.map(({ id, src }) => [id, src]),
  async show(page, src, theme) {
    setTheme(document.documentElement, theme);
    const ends = await lightOf(src), words = showLimit(ends, theme);
    here = page;
    putPage = (name) => flushSync(() => root.render(<OverPicture key={src + theme} page={name} src={src} most={MOST_SHOWN} words={words} ahead={LINE_AHEAD[theme]} />));
    putPage(page);
    await Promise.all([...document.fonts].map((face) => face.load()));
    await pause(50);
    await document.querySelector<HTMLImageElement>('.wl-sky-ground__picture')!.decode();
    faded = words < MOST_SHOWN;
    return { words, longest };
  },
  turned: () => turned.splice(0), words: () => groundsOf(), step: () => [stepsOf(), MOST_FADE_STEP],
};
declare global {
  interface Window {
    behind: { pages: string[]; shipped: [string, string][]; show: (page: string, src: string, theme: 'dark' | 'light') => Promise<{ words: number; longest: number }>; words: typeof groundsOf; step: () => number[]; changes: () => Promise<string[]>; cost: typeof cost; turned: () => string[]; moves: () => number };
  }
}
