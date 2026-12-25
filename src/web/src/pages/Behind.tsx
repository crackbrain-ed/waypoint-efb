// What is behind every page: the picture the pilot chose, under the sky of the moment. LineApp puts it around the pages; the sky of a page
// (PageSky.tsx) draws it. What Settings has under a slider is drawn here before it is saved.
import { createContext, useEffect, useLayoutEffect, useMemo, useState, useSyncExternalStore, type ReactNode } from 'react';
import { compose, shippedWallpapers } from '../components/Wallpaper.tsx';
import { behindOf, PANEL, showLimit, shownOf, tintOf, type Colour, type Ends } from '../stage/behind.ts';
import type { Theme } from '../ui/base/theme.ts';
import { aircraftFor } from '../wallpaperAircraft.ts';
import { pictureLight } from '../wire/pictureLight.ts';
import type { Told } from './registry.ts';

/** The pilot's own pictures, which only App can read: they need the page's token. */
export interface Pictures { ownUrl?: string; thumb: (id: string) => Promise<Blob | null> }
/** What a slider stands at and the core does not have yet. */
export interface Draft { show?: number; solid?: number }
export interface BehindNow {
  /** The picture that is drawn, and the sky over it: from 0 to 1. Null: the sky alone. */
  drawn: { src: string; veil: number; tint: Colour | null } | null;
  thumb: Pictures['thumb'];
  draft: Draft;
  setDraft: (change: (now: Draft) => Draft) => void;
}
export const BehindContext = createContext<BehindNow>({ drawn: null, thumb: () => Promise.resolve(null), draft: {}, setDraft: () => {} });

const themeNow = (): Theme => (document.documentElement.getAttribute('data-wl-theme') === 'light' ? 'light' : 'dark');
function onTheme(told: () => void) {
  const watch = new window.MutationObserver(told);
  watch.observe(document.documentElement, { attributes: true, attributeFilter: ['data-wl-theme'] });
  return () => watch.disconnect();
}
/** The theme that is on now, also right after it was changed. */
export const useTheme = (): Theme => useSyncExternalStore(onTheme, themeNow);

export const shippedSrc = (id: string): string | undefined => shippedWallpapers.find((w) => w.id === id)?.src;

/** The light of a picture. Null while it is read, and where it can't be. */
export function useEnds(id: string | null, src: string | undefined): Ends | null {
  const [seen, setSeen] = useState<{ id: string; ends: Ends | null } | null>(null);
  useEffect(() => {
    if (id === null || !src) return;
    let gone = false;
    void pictureLight(id, src).then((ends) => { if (!gone) setSeen({ id, ends }); });
    return () => { gone = true; };
  }, [id, src]);
  return seen && seen.id === id ? seen.ends : null;
}

/** The scene with the booked aircraft in it. The scene alone until it is made, and where it can't be. */
function useScene(id: string | null, aircraft: ReturnType<typeof aircraftFor>): { key: string; url: string } | null {
  const [made, setMade] = useState<{ of: string; key: string; url: string } | null>(null), code = id === null ? null : aircraft?.code ?? null, phase = aircraft?.phase;
  useEffect(() => {
    if (id === null || code === null) return setMade(null);
    let gone = false;
    compose(id, code, phase).then((next) => { if (!gone && next) setMade({ of: id, ...next }); }, () => {});
    return () => { gone = true; };
  }, [id, code, phase]);
  return code !== null && made?.of === id ? made : null;
}

export function Behind({ told, pictures, children }: { told: Told; pictures: Pictures; children: ReactNode }) {
  const now = behindOf(told), theme = useTheme(), [draft, setDraft] = useState<Draft>({}), { thumb, ownUrl } = pictures;
  const id = now?.shown.id ?? null, own = !!now?.shown.own, plain = id === null ? undefined : own ? ownUrl : shippedSrc(id);
  const scene = useScene(own ? null : id, aircraftFor(now?.shown, told, false)), src = scene?.url ?? plain;
  const ends = useEnds(id, plain), withAircraft = useEnds(scene?.key ?? null, scene?.url), tint = tintOf(now?.shown.tint, theme);
  const limit = useMemo(() => Math.min(showLimit(ends, theme, tint), scene ? showLimit(withAircraft, theme, tint) : 100), [ends, withAircraft, theme, tint?.join(), !scene]);
  const strength = now?.shown.strength ?? 0, share = Math.min(limit, draft.show ?? shownOf(strength, limit)), solid = draft.solid ?? now?.solid ?? 100;
  const drawn = useMemo(() => (src === undefined ? null : { src, veil: 1 - share / 100, tint }), [src, share, tint?.join()]), boxes = drawn && solid < 100 ? `rgba(${[...PANEL[theme], solid / 100].join(', ')})` : null;
  useLayoutEffect(() => {
    if (!boxes) return;
    const { style } = document.documentElement;
    // With commas: a tablet's browser of 2017 reads no other way, and nothing changes what a script writes.
    style.setProperty('--wl-color-box', boxes);
    return () => { style.removeProperty('--wl-color-box'); };
  }, [boxes]);
  return (
    <BehindContext.Provider value={useMemo(() => ({ drawn, thumb, draft, setDraft }), [drawn, thumb, draft])}>{children}</BehindContext.Provider>
  );
}
