// The set of whole pages under every sky (scenes/themes/): the page's own scene, drawn with its own data, under a sunset, by day
// and at night. What a page looks like stands in its own scene; here is only the sky behind it.
import { useSyncExternalStore, type ReactNode } from 'react';
import { Ground } from '../shell/AppShell.tsx';
import { Over } from './over.ts';
import { checkPage, LIGHT, type Time } from './page.tsx';
import type { Scene } from './scene.ts';
import { Sky, skyOf } from './weather.tsx';

export const TIMES: Time[] = ['low', 'day', 'night'];
const theme = () => (document.documentElement.getAttribute('data-wl-theme') === 'light' ? 'light' : 'dark');

/** Kept are the pictures of the sunset, wide and on a phone; the rest is measured in every run and not kept. */
export const kept: Scene['kept'] = { low: [[1280, 800], [390, 844]], day: [], night: [] };

export function UnderSky({ view, children }: { view?: string; children: ReactNode }) {
  const lights = LIGHT[TIMES.find((t) => t === view) ?? 'low'];
  useSyncExternalStore(() => () => {}, theme);
  return <Over.Provider value={skyOf(lights)}><Ground.Provider value={<Sky lights={lights} />}>{children}</Ground.Provider></Over.Provider>;
}

/** Every word can be read on the sky behind it, and the page keeps what its own scene asks of it. */
export const holds = (own: Scene['check'], view: string) => (): string[] => [...new Set([...checkPage(), ...(own?.(view) ?? [])])];
