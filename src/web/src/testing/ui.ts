// One component of ui/ by itself under jsdom, for the test beside it. dom.ts does the same for the whole page of today and
// is slower for it. The .tsx files come through Vite, as node can't run them. The server is closed when the file's tests end.
import { after } from 'node:test';
import { fileURLToPath } from 'node:url';
import { JSDOM } from 'jsdom';
import type { ComponentType, ReactNode } from 'react';
import { createServer } from 'vite';

export const { window } = new JSDOM('<!doctype html><html><body class="wl-root"></body></html>', { url: 'http://127.0.0.1/', pretendToBeVisual: true });
for (const name of ['window', 'document', 'navigator', 'Node', 'Element', 'HTMLElement', 'HTMLInputElement', 'SVGElement', 'Event', 'MouseEvent', 'KeyboardEvent', 'FocusEvent']) {
  Object.defineProperty(globalThis, name, { value: (window as unknown as Record<string, unknown>)[name] ?? window, configurable: true, writable: true });
}
for (const name of ['requestAnimationFrame', 'cancelAnimationFrame', 'getComputedStyle'] as const) Object.assign(globalThis, { [name]: window[name].bind(window) });
Object.assign(globalThis, { IS_REACT_ACT_ENVIRONMENT: true, __TABLET__: false });

const { act, createElement } = await import('react');
const { createRoot } = await import('react-dom/client');
export { act, createElement };

const server = await createServer({
  root: fileURLToPath(new URL('../..', import.meta.url)), configFile: false, define: { __TABLET__: 'false' },
  oxc: { jsx: { runtime: 'automatic' } }, optimizeDeps: { noDiscovery: true },
  server: { middlewareMode: true, hmr: false, ws: false, watch: null }, appType: 'custom', logLevel: 'silent',
});
const roots: { unmount(): void }[] = [];
after(async () => {
  act(() => roots.forEach((root) => root.unmount()));
  await server.close();
});

/** A component by its file: `await part('base/Button')`. What is no component has its ending: `part('lib/moves.ts', 'useWeather')`. */
export async function part<P = any>(path: string, name = path.slice(path.lastIndexOf('/') + 1)): Promise<ComponentType<P>> {
  return (await server.ssrLoadModule(`/src/ui/${path}${path.endsWith('.ts') ? '' : '.tsx'}`))[name];
}

/** Draws into a place of its own. `again` draws the same place with something else. */
export function draw(what: ReactNode) {
  const place = window.document.body.appendChild(window.document.createElement('div')), root = createRoot(place);
  roots.push(root);
  const again = (next: ReactNode) => act(() => root.render(next));
  again(what);
  const find = <T extends Element = HTMLElement>(selector: string): T => {
    const found = place.querySelector<T>(selector);
    if (!found) throw new Error(`no ${selector} in ${place.innerHTML}`);
    return found;
  };
  return { place, find, again };
}

/** A press with the mouse or the finger. */
export const click = (on: Element) => act(() => { (on as HTMLElement).click(); });

/** What a chart has drawn, as it was handed to React: the same object as long as its draw function has not run again. */
export const drawingOf = (place: Element): unknown => {
  const svg = place.querySelector('svg.wl-chart')!, key = Object.keys(svg).find((k) => k.startsWith('__reactProps$'))!;
  return (svg as unknown as Record<string, { children: unknown }>)[key].children;
};
