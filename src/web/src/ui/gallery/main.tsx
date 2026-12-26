// The gallery: ?scene=Button shows one scene alone, &view= one view of it, &theme=light and &still as they say.
// Without a scene, all of them. The one file of ui/ that reads the address and looks for files.
import { useEffect, type ReactNode } from 'react';
import { createRoot } from 'react-dom/client';
import { setTheme } from '../base/theme.ts';
import { after, look } from './look.ts';
import { isPage, type Scene } from './scene.ts';

const scenes = Object.fromEntries(Object.entries(import.meta.glob<Scene>('./scenes/**/*.tsx', { eager: true }))
  .map(([path, scene]) => [path.slice('./scenes/'.length, -'.tsx'.length), scene]));

const asked = new URLSearchParams(location.search), name = asked.get('scene'), view = asked.get('view') ?? undefined, theme = asked.get('theme') === 'light' ? 'light' : 'dark', still = asked.has('still');
setTheme(document.documentElement, theme);
if (still) document.documentElement.setAttribute('data-wl-motion', 'still');

/** The address of a scene, in the theme and the movement of now. */
const to = (more: Record<string, string>, keep = true) => `?${new URLSearchParams({ ...(keep && { theme, ...(still && { still: '' }) }), ...more })}`;

function Index() {
  const names = Object.keys(scenes).sort();
  return (
    <main className="g-index">
      <h1>The gallery of Line</h1>
      <nav>
        <a href={to({ theme: 'dark' })}>Dark</a><a href={to({ theme: 'light' })}>Light</a>
        <a href={to({ theme }, false)}>Movement</a><a href={to({ still: '' })}>Still</a>
      </nav>
      <h2>Pages</h2>
      <nav>{names.filter(isPage).flatMap((n) => (scenes[n].views ?? ['']).map((v) => <a key={n + v} href={to({ scene: n, ...(v && { view: v }) })}>{[n, v].filter(Boolean).join(', ')}</a>))}</nav>
      {names.filter((n) => !isPage(n)).map((n) => {
        const { default: Draw, views = [undefined] } = scenes[n];
        return (
          <section key={n}>
            <h2>{n}</h2>
            <nav>{views.map((v) => <a key={v ?? ''} href={to({ scene: n, ...(v && { view: v }) })}>{v ?? 'alone'}</a>)}</nav>
            <Draw view={views[0]} />
          </section>
        );
      })}
    </main>
  );
}

/** Says when the page is drawn with its typeface, so that a picture can be taken. */
function Drawn({ children }: { children: ReactNode }) {
  useEffect(() => {
    void Promise.all([...document.fonts].map((face) => face.load())).then(() => document.fonts.ready).then(() => { window.gallery!.ready = true; });
  }, []);
  return children;
}

declare global {
  interface Window {
    /** For scripts/gallery.mjs. */
    gallery?: { ready: boolean; scenes: { name: string; views: string[]; sizes: [number, number][]; keys: Record<string, string[]>; smooth: string[]; kept?: Scene['kept']; stillAlike?: boolean; stillElsewhere?: boolean }[]; look: (width: number, height: number) => string[]; after: (any?: boolean) => string[] | boolean };
  }
}
const scene = name !== null && Object.hasOwn(scenes, name) ? scenes[name] : undefined;
window.gallery = {
  ready: false,
  scenes: Object.entries(scenes).map(([n, { views = [''], sizes = [], keys = {}, smooth = [], kept, stillAlike, stillElsewhere }]) => ({ name: n, views, sizes, keys, smooth, kept, stillAlike, stillElsewhere })),
  look: (width, height) => (scene ? look(name!, scene, view, width, height) : [`there is no scene ${name}`]),
  after,
};
createRoot(document.getElementById('gallery')!).render(<Drawn>{scene ? <div className="g-scene"><scene.default view={view} /></div> : <Index />}</Drawn>);
