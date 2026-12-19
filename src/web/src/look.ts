// The Look values the page applies to the whole document: tips, movement and panel solidity.
import type { Snapshot } from './state.ts';

export interface Look { panelOpacity: number; showTips: boolean; reduceMotion: boolean }
export const defaultLook: Look = { panelOpacity: 100, showTips: true, reduceMotion: false };

/** The snapshot's look; its defaults while the core leaves it out. */
export function lookOf(snapshot: Snapshot | null): Look {
  return { ...defaultLook, ...(snapshot?.look ?? {}) };
}

export interface RootAttributes { 'data-tips'?: 'off'; 'data-motion'?: 'reduced'; '--panel-opacity'?: string }

/** What goes on the root element. Panels are solid unless a wallpaper is drawn. */
export function rootAttributes(look: Look, wallpaperShown: boolean): RootAttributes {
  const out: RootAttributes = {};
  if (!look.showTips) out['data-tips'] = 'off';
  if (look.reduceMotion) out['data-motion'] = 'reduced';
  if (wallpaperShown) out['--panel-opacity'] = `${look.panelOpacity}%`;
  return out;
}

/** Puts the attributes on the root, and takes off the ones that no longer apply. */
export function applyRoot(root: HTMLElement, attributes: RootAttributes): void {
  for (const name of ['data-tips', 'data-motion'] as const) {
    if (attributes[name]) root.setAttribute(name, attributes[name]); else root.removeAttribute(name);
  }
  if (attributes['--panel-opacity']) root.style.setProperty('--panel-opacity', attributes['--panel-opacity']);
  else root.style.removeProperty('--panel-opacity');
}
