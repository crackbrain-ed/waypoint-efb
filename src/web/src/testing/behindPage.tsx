// The page of scripts/behindWords.mjs: the scenes of the gallery over any picture, with the light the page itself measures and the limits it sets.
import { flushSync } from 'react-dom';
import { createRoot } from 'react-dom/client';
import { shippedWallpapers } from '../components/Wallpaper.tsx';
import { limitsOf, LINE_AHEAD, MOST_SHOWN, showLimit, tintOf } from '../stage/behind.ts';
import { setTheme } from '../ui/base/theme.ts';
import { MOST_FADE_STEP, stepsOf } from '../ui/gallery/fadeStep.ts';
import { groundsOf } from '../ui/gallery/readable.ts';
import { keyOf } from '../ui/gallery/keptLimits.ts';
import bright from '../ui/gallery/pictures/bright.svg?no-inline';
import busy from '../ui/gallery/pictures/busy.svg?no-inline';
import dark from '../ui/gallery/pictures/dark.svg?no-inline';
import evening from '../ui/gallery/pictures/evening.svg?no-inline';
import morning from '../ui/gallery/pictures/morning.svg?no-inline';
import Away from '../ui/gallery/scenes/away.tsx';
import Debrief from '../ui/gallery/scenes/debrief.tsx';
import Starting from '../ui/gallery/scenes/starting.tsx';
import { OverPicture, pages } from '../ui/gallery/scenes/behind.tsx';
import { CELL, sharesOf } from '../ui/lib/fade.ts';
import type { LimitsUnder } from '../ui/shell/SkyGround.tsx';
import { partsOf, pictureLight } from '../wire/pictureLight.ts';

// More pages than the gallery keeps: a time away, one with two questions at once, the apps being started, and the debrief, which is some screens long.
Object.assign(pages, { away: () => <Away view="away" />, called: () => <Away view="called" />, asked: () => <Away view="asked" />, debrief: () => <Debrief view="done" />,
  starting: () => <Starting view="many" />, failed: () => <Starting view="twelveFailed" /> });
const root = createRoot(document.getElementById('gallery')!), pause = (ms: number) => new Promise((ok) => { setTimeout(ok, ms); });
let limits: LimitsUnder | null = null;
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
/** How often the fade was drawn. */
let drawings = 0;
const put = CanvasRenderingContext2D.prototype.putImageData;
CanvasRenderingContext2D.prototype.putImageData = function counted(this: CanvasRenderingContext2D, ...all: unknown[]) { drawings++; (put as (...given: unknown[]) => void).apply(this, all); } as typeof put;
/** The end of the next frame: what was changed before it has been drawn. */
const drawn = () => new Promise<void>((ok) => { requestAnimationFrame(() => { const after = new MessageChannel(); after.port1.onmessage = () => ok(); after.port2.postMessage(null); }); });
const main = () => document.querySelector<HTMLElement>('.wl-app-shell__stage, .wl-app-shell__page')!, fade = () => document.querySelector<HTMLCanvasElement>('.wl-sky-ground__fade');
/** The first frame of each new size of the window, a turned device among them. */
const turned: string[] = [];
addEventListener('resize', () => { void drawn().then(() => { const canvas = fade(); if (canvas && (canvas.width !== Math.ceil(innerWidth / CELL) || canvas.height !== Math.ceil(innerHeight / CELL))) turned.push(`turned to ${innerWidth}x${innerHeight}: the first frame has the fade of before`); }); });
let putPage: (page: string) => void = () => {};
/** Changes, moves and scrolls the words, opens what opens and puts another page in the place: the fade is not drawn anew for any of it. */
async function changes(): Promise<string[]> {
  const wrong: string[] = [], shell = document.querySelector('.wl-app-shell')!;
  await pause(700);
  let was = drawings;
  const same = (what: string) => { if (drawings !== was) wrong.push(`${what}: the fade was drawn ${drawings - was} times`); was = drawings; };
  await pause(500);
  same('nothing changed');
  const word = document.createElement('b');
  shell.append(word);
  for (let n = 0; n < 5; n++) { word.textContent = `New words ${n}`; word.style.cssText = `position: absolute; left: ${n * 9}%; top: ${n * 20}%`; await drawn(); }
  word.remove();
  same('new words that move');
  for (const share of [0.13, 1, 0]) { main().scrollTop = share * main().scrollHeight; await drawn(); }
  same('scrolled');
  for (const opens of [...document.querySelectorAll<HTMLElement>('.wl-app-shell [aria-expanded="false"], .wl-app-shell summary')].slice(0, 3)) for (let n = 0; n < 2; n++) { opens.click(); await drawn(); }
  same('something opened and closed');
  // Another page can have another sky: then it is drawn once.
  for (const other of [...Object.keys(pages).filter((name) => name !== here), here]) {
    putPage(other);
    const first = fade();
    await drawn();
    if (first && first.width !== Math.ceil(innerWidth / CELL)) wrong.push(`${other} in its place: the first frame has no fade`);
    if (drawings > was + 1) wrong.push(`${other} in its place: the fade was drawn ${drawings - was} times`);
    was = drawings;
  }
  await pause(300);
  return wrong;
}
/** How long it takes to work out the fade, in ms: the middle of 21. */
function cost(): number {
  if (!limits) return 0;
  const under = limits(null);
  return Array.from({ length: 21 }, () => { const from = performance.now(); sharesOf(under, MOST_SHOWN / 100, innerWidth, innerHeight); return performance.now() - from; }).sort((a, b) => a - b)[10];
}
/** What the gallery has to know of its own pictures (ui/gallery/keptLimits.ts): for each sky its pages have, in parts four times as large. */
async function kept(): Promise<Record<string, string>> {
  const all: Record<string, string> = {};
  for (const [picture, src, accent] of [['bright', bright, 'theme'], ['dark', dark, 'theme'], ['busy', busy, 'theme'], ['evening', evening, 'blue'], ['morning', morning, 'theme']] as const) for (const theme of ['dark', 'light'] as const) {
    setTheme(document.documentElement, theme);
    const tint = tintOf(accent, theme), ends = await lightOf(src), parts = partsOf(src)!;
    if (showLimit(ends, theme, tint) === MOST_SHOWN) continue;
    const told: LimitsUnder = (sky) => {
      const now = limitsOf(parts, ends, theme, tint, sky);
      all[keyOf(picture, theme, tint, sky)] = [now.even, ...Array.from({ length: now.bands * 160 }, (_, i) => Math.min(...Array.from({ length: 16 }, (_x, n) => now.shares[(Math.floor(i / 16) * 4 + (n >> 2)) * now.cols + (i % 16) * 4 + (n % 4)])))].map((share) => String.fromCharCode(48 + Math.round(100 * share))).join('');
      return now;
    };
    for (const page of Object.keys(pages)) flushSync(() => root.render(<OverPicture key={src + theme} page={page} src={src} most={MOST_SHOWN} words={0} limits={told} tint={tint} ahead={1} />));
  }
  return all;
}
const accents = ['theme', 'blue', 'amber'] as const;
window.behind = {
  accents, changes, cost, kept, moves: () => document.getAnimations().filter((a) => a.effect instanceof KeyframeEffect && a.effect.target?.closest('.wl-sky-ground')).length,
  pages: Object.keys(pages), shipped: shippedWallpapers.map(({ id, src }) => [id, src]),
  async show(page, src, theme, accent = 'theme') {
    setTheme(document.documentElement, theme);
    const tint = tintOf(accent, theme), ends = await lightOf(src), words = showLimit(ends, theme, tint), parts = partsOf(src)!;
    limits = words < MOST_SHOWN ? (sky) => limitsOf(parts, ends, theme, tint, sky) : null;
    const now = limits;
    here = page;
    putPage = (name) => flushSync(() => root.render(<OverPicture key={src + theme + accent} page={name} src={src} most={MOST_SHOWN} words={words} limits={now} tint={tint} ahead={LINE_AHEAD[theme]} />));
    putPage(page);
    await Promise.all([...document.fonts].map((face) => face.load()));
    await pause(50);
    await document.querySelector<HTMLImageElement>('.wl-sky-ground__picture')!.decode();
    return { longest };
  },
  /** One screen further down. False at the end of the page, and then it is at its top again. */
  further: () => { const page = main(), more = page.scrollHeight - page.clientHeight - page.scrollTop > 1; page.scrollTop = more ? page.scrollTop + page.clientHeight * 0.9 : 0; return more; },
  turned: () => turned.splice(0), words: () => groundsOf(), step: () => [stepsOf(), MOST_FADE_STEP],
};
declare global {
  interface Window {
    behind: { accents: readonly (typeof accents)[number][]; pages: string[]; shipped: [string, string][]; show: (page: string, src: string, theme: 'dark' | 'light', accent?: (typeof accents)[number]) => Promise<{ longest: number }>; words: typeof groundsOf; step: () => number[]; changes: () => Promise<string[]>; cost: typeof cost; kept: typeof kept; further: () => boolean; turned: () => string[]; moves: () => number };
  }
}
