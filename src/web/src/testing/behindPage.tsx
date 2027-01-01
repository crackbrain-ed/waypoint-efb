// The page of scripts/behindWords.mjs: the scenes of the gallery over any picture, as pages/Behind.tsx really gives it: with the light it measures and the limits it sets.
import { useContext, type ReactNode } from 'react';
import { flushSync } from 'react-dom';
import { createRoot } from 'react-dom/client';
import { shippedWallpapers } from '../wallpapers.ts';
import { Behind, BehindContext, type BehindNow } from '../pages/Behind.tsx';
import type { Told } from '../pages/registry.ts';
import { limitsOf, MOST_SHOWN, strengthOf, showLimit, tintOf } from '../stage/behind.ts';
import { setTheme } from '../ui/base/theme.ts';
import { MOST_FADE_STEP, stepsOf } from '../ui/gallery/fadeStep.ts';
import { groundsOf } from '../ui/gallery/readable.ts';
import { keyOf, packed } from '../ui/gallery/keptLimits.ts';
import { Over } from '../ui/gallery/over.ts';
import bright from '../ui/gallery/pictures/bright.svg?no-inline';
import busy from '../ui/gallery/pictures/busy.svg?no-inline';
import dark from '../ui/gallery/pictures/dark.svg?no-inline';
import evening from '../ui/gallery/pictures/evening.svg?no-inline';
import morning from '../ui/gallery/pictures/morning.svg?no-inline';
import Away from '../ui/gallery/scenes/away.tsx';
import Before from '../ui/gallery/scenes/before.tsx';
import Debrief from '../ui/gallery/scenes/debrief.tsx';
import Events from '../ui/gallery/scenes/events.tsx';
import Starting from '../ui/gallery/scenes/starting.tsx';
import Flows from '../ui/gallery/scenes/flows.tsx';
import Insights from '../ui/gallery/scenes/insights.tsx';
import Aircraft from '../ui/gallery/scenes/insights-aircraft.tsx';
import Airports from '../ui/gallery/scenes/insights-airports.tsx';
import Answer from '../ui/gallery/scenes/insights-answer.tsx';
import Approach from '../ui/gallery/scenes/insights-approach.tsx';
import Descent from '../ui/gallery/scenes/insights-descent.tsx';
import Evening from '../ui/gallery/scenes/insights-evening.tsx';
import Evenings from '../ui/gallery/scenes/insights-evenings.tsx';
import Flight from '../ui/gallery/scenes/insights-flight.tsx';
import Focus from '../ui/gallery/scenes/insights-focus.tsx';
import FlightSet from '../ui/gallery/scenes/insights-set.tsx';
import Go from '../ui/gallery/scenes/insights-go.tsx';
import Landings from '../ui/gallery/scenes/insights-landings.tsx';
import Last20 from '../ui/gallery/scenes/insights-last20.tsx';
import Plan from '../ui/gallery/scenes/insights-plan.tsx';
import Passport from '../ui/gallery/scenes/insights-passport.tsx';
import You from '../ui/gallery/scenes/insights-you.tsx';
import Resume from '../ui/gallery/scenes/resume.tsx';
import Stages from '../ui/gallery/scenes/stages.tsx';
import { Ground } from '../ui/shell/AppShell.tsx';
import { Sky } from '../ui/gallery/weather.tsx';
import { OverPicture, pages } from '../ui/gallery/scenes/behind.tsx';
import { draw, places } from './paleParts.ts';
import { CELL, sharesOf } from '../ui/lib/fade.ts';
import { SOFT } from '../ui/lib/soft.ts';
import type { LimitsUnder } from '../ui/shell/SkyGround.tsx';
import { partsOf, pictureLight } from '../wire/pictureLight.ts';

// More pages than the gallery keeps: a time away, one with two questions at once, the apps being started, the tag of a wrong altimeter setting, a flight that was interrupted, Flows, and those that are some screens long.
Object.assign(pages, { away: () => <Away view="away" />, called: () => <Away view="called" />, asked: () => <Away view="asked" />, debrief: () => <Debrief view="done" />,
  starting: () => <Starting view="many" />, failed: () => <Starting view="twelveFailed" />, altimeter: () => <Stages view="altimeter" />, inches: () => <Stages view="inches" />, resume: () => <Resume view="interrupted" />, flows: () => <Flows view="apps" /> });
/** The page before a flight and the other parts of the Logbook: over some of the pictures only. */
// Each view of the events is a page of its own: else its globe would still be turning from one to the next while it is measured.
const parts = { events: () => <Events key="full" view="full" />, eventsFlight: () => <Events key="flight" view="flight" />, eventsOff: () => <Events key="off" view="off" />, blank: () => <Before view="first" />, ready: () => <Before view="ready" />, own: () => <Before view="own" />, off: () => <Before view="off" />, insights: () => <Insights view="last" />, focus: () => <Focus />, goal: () => <Focus view="page" />, go: () => <Go view="ideas" />, you: () => <You />, aircraft: () => <Aircraft />, airports: () => <Airports />, evenings: () => <Evenings />, evening: () => <Evening />, atc: () => <Evening view="atc" />, last20: () => <Last20 />, passport: () => <Passport />, approach: () => <Approach />, descent: () => <Descent />, answer: () => <Answer />, flight: () => <Flight />, landings: () => <Landings />, set: () => <FlightSet view="late" />, plan: () => <Plan />, told: () => <Plan view="told" />, route: () => <Plan view="route" /> };
Object.assign(pages, parts);
/** What Behind.tsx says is behind the page, handed to a scene of the gallery. */
let given: BehindNow['drawn'] = null;
/** The page as it was: one veil, as thin as the words allow, over all of the picture. */
let before = false;
function Through({ children }: { children: ReactNode }) {
  given = useContext(BehindContext).drawn;
  return <Over.Provider value={given && { picture: given.src, veil: before ? given.words : given.veil, words: given.words, limits: before ? null : given.limits, tint: given.tint }}><Ground.Provider value={<Sky lights={['day']} />}>{children}</Ground.Provider></Over.Provider>;
}
const noThumb = () => Promise.resolve(null);
const root = createRoot(document.getElementById('gallery')!), pause = (ms: number) => new Promise((ok) => { setTimeout(ok, ms); });
let longest = 0, here = '';
/** The longest time anything held the page up while a picture was measured. */
async function lightOf(src: string, id = src) {
  let last = performance.now(), on = true;
  const beat = () => { const now = performance.now(); longest = Math.max(longest, now - last); last = now; if (on) setTimeout(beat, 0); };
  const image = new Image();
  image.src = src;
  await image.decode();
  longest = 0;
  last = performance.now();
  beat();
  const ends = await pictureLight(id, src);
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
  if (!given?.limits) return 0;
  const under = given.limits(null);
  return Array.from({ length: 21 }, () => { const from = performance.now(); sharesOf(under, MOST_SHOWN / 100, innerWidth, innerHeight); return performance.now() - from; }).sort((a, b) => a - b)[10];
}
/** What the gallery has to know of its own pictures (ui/gallery/keptLimits.ts): for each sky its pages have. */
async function kept(): Promise<Record<string, string>> {
  const all: Record<string, string> = {};
  for (const [picture, src, accent] of [['bright', bright, 'theme'], ['dark', dark, 'theme'], ['busy', busy, 'theme'], ['evening', evening, 'blue'], ['morning', morning, 'theme']] as const) for (const theme of ['dark', 'light'] as const) {
    setTheme(document.documentElement, theme);
    const tint = tintOf(accent, theme), ends = await lightOf(src), parts = partsOf(src)!;
    if (showLimit(ends, theme, tint) === MOST_SHOWN) continue;
    const told: LimitsUnder = (sky) => {
      const now = limitsOf(parts, ends, theme, tint, sky);
      all[keyOf(picture, theme, tint, sky)] = packed([now.even, ...now.shares]);
      return now;
    };
    for (const page of Object.keys(pages)) flushSync(() => root.render(<OverPicture key={src + theme} page={page} src={src} most={MOST_SHOWN} words={0} limits={told} tint={tint} ahead={1} />));
  }
  return all;
}
const accents = ['theme', 'blue', 'amber'] as const;
window.behind = {
  accents, changes, cost, kept, moves: () => document.getAnimations().filter((a) => a.effect instanceof KeyframeEffect && a.effect.target?.closest('.wl-sky-ground')).length,
  pages: Object.keys(pages), parts: Object.keys(parts), shipped: shippedWallpapers.map(({ id, src }) => [id, src]),
  async show(page, src, theme, accent = 'theme') {
    setTheme(document.documentElement, theme);
    const own = !shippedWallpapers.some((one) => one.src === src), id = own ? src : shippedWallpapers.find((one) => one.src === src)!.id;
    await lightOf(src, id);
    // The slider at its highest.
    const told = { wallpaper: { id, own, strength: strengthOf(MOST_SHOWN), tint: accent, showAircraft: false }, look: { panelOpacity: 100 } } as unknown as Told, pictures = { ownUrl: own ? src : undefined, thumb: noThumb };
    here = page;
    putPage = (name) => flushSync(() => root.render(<Behind key={src + theme + accent} told={told} lost={false} pictures={pictures}><Through>{pages[name]()}</Through></Behind>));
    putPage(page);
    await Promise.all([...document.fonts].map((face) => face.load()));
    await pause(50);
    // What comes in once has come.
    await Promise.all(document.getAnimations().filter((one) => Number.isFinite(one.effect?.getComputedTiming().endTime)).map((one) => one.finished.catch(() => {})));
    if (given?.src !== src || given.veil !== 1 - MOST_SHOWN / 100) throw new Error(`${page}: another picture is behind it`);
    await document.querySelector<HTMLImageElement>('.wl-sky-ground__picture')!.decode();
    return { longest };
  },
  /** One screen further down. False at the end of the page, and then it is at its top again. */
  further: () => { const page = main(), more = page.scrollHeight - page.clientHeight - page.scrollTop > 1; page.scrollTop = more ? page.scrollTop + page.clientHeight * 0.9 : 0; return more; },
  /** The quiet parts of the page, now or as it was before the picture was stronger. */
  pale(what, was) {
    if (before !== was) {
      before = was;
      const theme = document.documentElement.getAttribute('data-wl-theme') === 'light' ? 'light' : 'dark', { style } = document.documentElement;
      for (const [name, value] of Object.entries(SOFT[theme])) if (was) style.removeProperty(name); else style.setProperty(name, value);
      const down = main().scrollTop;
      putPage(here);
      main().scrollTop = down;
    }
    draw(what);
    return what === 'all' && !was ? places() : [];
  },
  /** The page has the fade it should have: one of this size, or none where every word can be read on all of the picture. */
  settled: () => { const canvas = fade(); return given?.limits ? canvas !== null && canvas.width === Math.ceil(innerWidth / CELL) && canvas.height === Math.ceil(innerHeight / CELL) : true; },
  /** What comes in once has come. A part of the line that is new fades in, and does so anew after the pale parts were looked at. */
  rests: () => !document.getAnimations().some((one) => one.playState === 'running' && Number.isFinite(one.effect?.getComputedTiming().endTime)),
  turned: () => turned.splice(0), words: () => groundsOf(), step: () => [stepsOf(), MOST_FADE_STEP],
};
declare global {
  interface Window {
    behind: { accents: readonly (typeof accents)[number][]; pages: string[]; parts: string[]; shipped: [string, string][]; show: (page: string, src: string, theme: 'dark' | 'light', accent?: (typeof accents)[number]) => Promise<{ longest: number }>; words: typeof groundsOf; rests: () => boolean; step: () => number[]; changes: () => Promise<string[]>; cost: typeof cost; kept: typeof kept; further: () => boolean; pale: (what: Parameters<typeof draw>[0], was: boolean) => ReturnType<typeof places>; turned: () => string[]; settled: () => boolean; moves: () => number };
  }
}
