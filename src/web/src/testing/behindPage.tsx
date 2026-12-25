// The page of scripts/behindWords.mjs: the scenes of the gallery over any picture, with the light the page itself measures and the limits it sets.
import { createRoot } from 'react-dom/client';
import '../../../../design-system/line/line.css';
import '../../../../design-system/line/icons.js';
import '../ui/gallery/gallery.css';
import { shippedWallpapers } from '../components/Wallpaper.tsx';
import { MOST_SHOWN, showLimit } from '../stage/behind.ts';
import { setTheme } from '../ui/base/theme.ts';
import { MOST_FADE_STEP, stepsOf } from '../ui/gallery/fadeStep.ts';
import { groundsOf } from '../ui/gallery/readable.ts';
import { OverPicture, pages } from '../ui/gallery/scenes/behind.tsx';
import { pictureLight } from '../wire/pictureLight.ts';

const root = createRoot(document.getElementById('gallery')!), pause = (ms: number) => new Promise((ok) => { setTimeout(ok, ms); });
let longest = 0;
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
window.behind = {
  pages: Object.keys(pages), shipped: shippedWallpapers.map(({ id, src }) => [id, src]),
  async show(page, src, theme) {
    setTheme(document.documentElement, theme);
    const ends = await lightOf(src), words = showLimit(ends, theme);
    root.render(<OverPicture key={page + src + theme} page={page} src={src} most={MOST_SHOWN} words={words} />);
    await Promise.all([...document.fonts].map((face) => face.load()));
    await pause(50);
    await document.querySelector<HTMLImageElement>('.wl-sky-ground__picture')!.decode();
    return { words, longest };
  },
  words: () => groundsOf(), step: () => [stepsOf(), MOST_FADE_STEP],
};
declare global {
  interface Window {
    behind: { pages: string[]; shipped: [string, string][]; show: (page: string, src: string, theme: 'dark' | 'light') => Promise<{ words: number; longest: number }>; words: typeof groundsOf; step: () => number[] };
  }
}
