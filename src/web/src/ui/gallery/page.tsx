// The page around the scenes of themes/: one frame, three skies, and what must hold on every one of them.
import { useEffect, useReducer, type ReactNode } from 'react';
import { AppShell, type Stage } from '../shell/AppShell.tsx';
import { Header } from '../shell/Header.tsx';
import { NavRail } from '../shell/NavRail.tsx';
import type { LimitsUnder, SkyColour } from '../shell/SkyGround.tsx';
import { NetState, type NetStateName } from '../shell/NetState.tsx';
import { PLACES } from './frame.ts';
import { measure } from './line.tsx';
import './page.css';
import { readable } from './readable.ts';
import type { Scene } from './scene.ts';
import { check as shell } from './scenes/AppShell.tsx';
import { Sky, type Light } from './weather.tsx';

/** The three skies of a scene, by their names as views: a sunset from the left to the right, the day and the night. */
export type Time = 'low' | 'day' | 'night';
export const TIMES: Time[] = ['low', 'day', 'night'];
export const LIGHT: Record<Time, [Light, Light, Light]> = { low: ['low', 'horizon', 'nautical'], day: ['day', 'day', 'day'], night: ['night', 'night', 'night'] };
export const timeOf = (view?: string): Time => TIMES.find((t) => t === view) ?? 'low';

export const press = { press: 'example', onPress: () => {} };
export const none = () => {};
/** The words of every list that opens. */
export const LIST = { close: 'Close', reading: 'Reading the list.', none: 'Nothing matches.', most: 'Type to find more.', count: (n: number) => `${n} rows` };

/** Pictures are kept of the sunset, wide and on a phone; of the day and the night only where a scene says so. Every sky is measured at every size. */
export const keptOf = (more: Partial<Record<Time, [number, number][]>> = {}): Scene['kept'] => ({ low: [[1280, 800], [390, 844]], day: [], night: [], ...more });

export interface PageProps {
  time: Time;
  place?: 'fly' | 'flows' | 'logbook' | 'settings';
  clock: string;
  net: [NetStateName, string, string?];
  /** No flight is chosen yet. */
  bare?: boolean;
  /** Charts and the radar can be used now. */
  outs?: boolean;
  /** A picture behind the page, and how strong the sky lies over it. */
  picture?: { src: string; veil: number; words?: number; limits?: LimitsUnder | null; tint?: SkyColour | null };
}

/** The frame of a page as every scene of themes/ has it. A stage is made again for each size: what stands in it follows the window. */
export function Page({ time, place = 'fly', clock, net: [state, text, short], bare = false, outs = false, picture, ...inside }: PageProps & ({ stage: () => Stage } | { children: ReactNode })) {
  // The pictures are taken in one page of many sizes.
  const [, again] = useReducer((n: number) => n + 1, 0);
  useEffect(() => { addEventListener('resize', again); return () => removeEventListener('resize', again); }, []);
  const frame = {
    place: 'pc' as const, sky: <Sky lights={LIGHT[time]} picture={picture?.src} veil={picture?.veil} words={picture?.words} limits={picture?.limits} tint={picture?.tint} />,
    nav: <NavRail places={PLACES} value={place} onPick={none} press="example" label="Places" mark="wayPoint" more={{ text: 'More', ...press }} />,
    header: <Header callsign={bare ? undefined : 'XAMPLE1'} route={bare ? undefined : <><b>XEXA</b> to <b>XEXB</b></>} meta={bare ? undefined : 'Example Air, XTWN'} clock={clock}
      net={<NetState state={state} text={text} short={short} {...press} />} outs={outs ? [{ text: 'Charts', ...press }, { text: 'Radar', press: 'radar', onPress: none }] : []} />,
  };
  return 'stage' in inside ? <AppShell {...frame} stage={inside.stage()} /> : <AppShell {...frame}>{inside.children}</AppShell>;
}
/** One airport fits a phone. */
export const isPhone = () => innerWidth <= 700;

/** A stage: the shell's bands hold, nothing is cut off, and every word can be read on the sky behind it. */
export const checkStage = (): string[] => [...shell('stage', false), ...measure(document.querySelector('[data-before]') !== null), ...readable()];
/** A page: nothing in it is wider than the page, and every word can be read. */
export function checkPage(): string[] {
  const main = document.querySelector('main')!, wrong = readable();
  if (main.scrollWidth > main.clientWidth) wrong.push(`the page is ${main.scrollWidth - main.clientWidth} px wider than its place`);
  return wrong;
}
