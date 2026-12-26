// The Look values that hold for the whole page: without movement by the pilot's own setting, or by the address of a run in the browser.
import type { Snapshot } from './state.ts';

export interface Look { panelOpacity: number; showTips: boolean; reduceMotion: boolean }
export const defaultLook: Look = { panelOpacity: 100, showTips: true, reduceMotion: false };

/** The snapshot's look; its defaults while the core leaves it out. */
export function lookOf(snapshot: Snapshot | null): Look {
  return { ...defaultLook, ...(snapshot?.look ?? {}) };
}

/** ?motion=still, once and with these exact words. Nothing in the page leads there, and nothing is kept. */
export const stillFrom = (search: string): boolean => {
  const said = search.replace(/^\?/, '').split('&').filter((part) => part.split('=')[0] === 'motion');
  return said.length === 1 && said[0] === 'motion=still';
};

/** The root says it, for the picture at the start (startPicture.ts). */
export function applyMotion(root: HTMLElement, { reduceMotion }: Look): void {
  if (reduceMotion) root.setAttribute('data-motion', 'reduced'); else root.removeAttribute('data-motion');
}
