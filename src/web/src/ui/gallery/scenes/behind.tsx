import { useSyncExternalStore, type ReactNode } from 'react';
import { MOST_FADE_STEP, stepsOf } from '../fadeStep.ts';
import { Ground } from '../../shell/AppShell.tsx';
import { Over } from '../over.ts';
import { checkPage } from '../page.tsx';
import bright from '../pictures/bright.svg?no-inline';
import busy from '../pictures/busy.svg?no-inline';
import dark from '../pictures/dark.svg?no-inline';
import { checkStage } from '../stagePage.tsx';
import { Sky } from '../weather.tsx';
import Cruise from './cruise.tsx';
import Dispatch from './dispatch.tsx';
import First from './first.tsx';
import Insights from './insights.tsx';
import Logbook from './logbook.tsx';
import Settings from './settings.tsx';
import Stages from './stages.tsx';

/** A picture behind each page at the slider's highest value: clear where the page is empty, faint behind the words. A bright one, a dark one and a busy one. */
export const pages: Record<string, () => ReactNode> = {
  before: () => <Dispatch view="plan" />, cruise: () => <Cruise view="flying" />, alert: () => <Stages view="warned" />,
  logbook: () => <Logbook view="flights" />, insights: () => <Insights view="last" />, settings: () => <Settings view="accounts" />, first: () => <First view="ways" />,
};
const PICTURES: Record<string, string> = { bright, dark, busy };
/** How much of each picture shows behind the words, in percent, as the page works it out of its light (stage/behind.test.ts). */
export const BEHIND: Record<string, Record<'dark' | 'light', number>> = { bright: { dark: 5, light: 60 }, dark: { dark: 60, light: 7 }, busy: { dark: 5, light: 6 } };
export const MOST = 60;

export const views = Object.keys(pages).flatMap((page) => Object.keys(PICTURES).map((picture) => `${page}-${picture}`));
export const kept: Record<string, [number, number][]> = {
  ...Object.fromEntries(views.map((v) => [v, []])), 'cruise-busy': [[1280, 800], [390, 844]], 'before-bright': [[1280, 800], [390, 844]], 'settings-busy': [[1280, 800]], 'insights-dark': [[1280, 800]],
};
/** What moves on these pages has its own scenes. */
export const stillElsewhere = true;
const theme = () => (document.documentElement.getAttribute('data-wl-theme') === 'light' ? 'light' : 'dark');

/** As the page sets it over a picture. */
export const AHEAD = { dark: 0.7, light: 0.8 };

export function OverPicture({ page, src, most, words, tint, ahead }: { ahead: number; page: string; src: string; most: number; words: number; tint?: [number, number, number] | null }) {
  return <Over.Provider value={{ picture: src, veil: 1 - most / 100, words: 1 - words / 100, tint }}><Ground.Provider value={<Sky lights={['day']} />}><div style={{ ['--wl-line-ahead' as string]: ahead }}>{pages[page]()}</div></Ground.Provider></Over.Provider>;
}
export default function Scene({ view = views[0] }: { view?: string }) {
  const [page, picture] = view.split('-'), now = useSyncExternalStore(() => () => {}, theme);
  return <OverPicture page={page} src={PICTURES[picture]} most={MOST} words={BEHIND[picture][now]} ahead={AHEAD[now]} />;
}
/** Every word can be read on what is really behind it, the drawn fade included, and the fade has no edge. */
export function check(view = views[0]): string[] {
  const step = stepsOf(), wrong = document.querySelector('.wl-app-shell__stage') ? checkStage() : checkPage();
  return step > MOST_FADE_STEP ? [...wrong, `${view}: the fade has an edge: ${step.toFixed(2)} % from one pixel to the next`] : wrong;
}
