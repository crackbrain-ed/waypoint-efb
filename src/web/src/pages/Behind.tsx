// What is behind every page: the picture the pilot chose, under the sky of the moment. LineApp puts it around the pages; the sky of a page
// (PageSky.tsx) draws it. What Settings has under a slider is drawn here before it is saved.
import { createContext, useEffect, useLayoutEffect, useMemo, useState, useSyncExternalStore, type ReactNode } from 'react';
import { compose, shippedWallpapers } from '../wallpapers.ts';
import { behindOf, limitsOf, LINE_AHEAD, MOST_SHOWN, PANEL, showLimit, shownOf, tintOf, type Colour, type Ends, type SkyNow } from '../stage/behind.ts';
import { canFade } from '../ui/lib/fade.ts';
import { SOFT } from '../ui/lib/soft.ts';
import type { Theme } from '../ui/base/theme.ts';
import type { LimitsUnder } from '../ui/shell/SkyGround.tsx';
import { aircraftFor } from '../wallpaperAircraft.ts';
import { partsOf, pictureLight } from '../wire/pictureLight.ts';
import type { Told } from './registry.ts';

/** The pilot's own pictures, which only App can read: they need the page's token. */
export interface Pictures { ownUrl?: string; thumb: (id: string) => Promise<Blob | null> }
/** What a slider stands at and the core does not have yet. */
export interface Draft { show?: number; solid?: number }
export interface BehindNow {
  /** The picture that is drawn, and the sky over it, where it is clearest and, unless it is faded, on the whole page: from 0 to 1. Null: the sky alone. */
  drawn: { src: string; veil: number; words: number; limits: LimitsUnder | null; tint: Colour | null } | null;
  /** The light of what is drawn, by the id of its picture: the slider ends where the page does. */
  light: { id: string; ends: Ends | null } | null;
  thumb: Pictures['thumb'];
  draft: Draft;
  setDraft: (change: (now: Draft) => Draft) => void;
}
export const BehindContext = createContext<BehindNow>({ drawn: null, light: null, thumb: () => Promise.resolve(null), draft: {}, setDraft: () => {} });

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

/** A picture whose light is not known, or not yet: it may have black and white anywhere. */
const UNREAD = { cols: 1, rows: 1, side: 1, wide: 1, high: 1, least: [0, 0, 0], most: [255, 255, 255] };
/** The scene with the booked aircraft in it, once it is made and its light is read: until then what was drawn before stays, with its own light. The scene alone where it can't be made. `waits`: the first one is on its way, and the scene alone was not to be seen before. */
function useScene(id: string | null, aircraft: ReturnType<typeof aircraftFor>, lost: boolean): { scene: { key: string; url: string; ends: Ends | null } | null; waits: boolean } {
  const [made, setMade] = useState<{ of: string; code: string; key: string; url: string; ends: Ends | null } | null>(null), [without, setWithout] = useState<string | null>(null), code = id === null ? null : aircraft?.code ?? null, phase = aircraft?.phase;
  useEffect(() => {
    if (id === null || code === null) { setWithout(id); return setMade(null); }
    let gone = false;
    compose(id, code, phase).then(async (next) => {
      const ends = next && await pictureLight(next.key, next.url);
      if (gone) return;
      if (next) setMade({ of: id, code, key: next.key, url: next.url, ends });
      setWithout(next ? null : id);
    }).catch(() => { if (!gone) setWithout(id); });
    return () => { gone = true; };
    // What did not come is asked for again once the core answers again.
  }, [id, code, phase, lost]);
  // In the tablet the next aircraft comes out of a file, which can be late or missing: the one before never stands in for it.
  const scene = code !== null && made?.of === id && (!__TABLET__ || made.code === code) ? made : null;
  return { scene, waits: code !== null && !scene && without !== id && made?.of !== id };
}

export function Behind({ told, lost, pictures, children }: { told: Told; lost: boolean; pictures: Pictures; children: ReactNode }) {
  const now = behindOf(told), theme = useTheme(), [draft, setDraft] = useState<Draft>({}), { thumb, ownUrl } = pictures;
  const id = now?.shown.id ?? null, own = !!now?.shown.own, plain = id === null ? undefined : own ? ownUrl : shippedSrc(id);
  const { scene, waits } = useScene(own ? null : id, aircraftFor(now?.shown, told, false), lost), src = scene?.url ?? plain;
  // The tablet reads the scene from its file first, and its light would come between: how much shows would change twice as the page opens.
  const alone = useEnds(id, plain), ends = scene ? scene.ends : __TABLET__ && waits ? null : alone, tint = tintOf(now?.shown.tint, theme);
  const limit = useMemo(() => showLimit(ends, theme, tint), [ends, theme, tint?.join()]), light = useMemo(() => (id === null ? null : { id, ends }), [id, ends]);
  const strength = now?.shown.strength ?? 0, most = canFade() ? MOST_SHOWN : limit, share = Math.min(most, draft.show ?? shownOf(strength, most)), behind = Math.min(limit, share), solid = draft.solid ?? now?.solid ?? 100;
  // What every word can be read on at the slider's highest value needs no fade.
  const part = scene?.key ?? id, limits = useMemo(() => { return limit < MOST_SHOWN ? (sky: SkyNow | null) => limitsOf((part !== null && partsOf(part)) || UNREAD, ends, theme, tint, sky) : null; }, [part, ends, limit, theme, tint?.join()]);
  const drawn = useMemo(() => (src === undefined ? null : { src, veil: 1 - share / 100, words: 1 - behind / 100, limits, tint }), [src, share, behind, limits, tint?.join()]), boxes = drawn && solid < 100 ? `rgba(${[...PANEL[theme], solid / 100].join(', ')})` : null;
  useLayoutEffect(() => {
    if (!boxes) return;
    const { style } = document.documentElement;
    // With commas: a tablet's browser of 2017 reads no other way, and nothing changes what a script writes.
    style.setProperty('--wl-color-box', boxes);
    return () => { style.removeProperty('--wl-color-box'); };
  }, [boxes]);
  const over = drawn !== null;
  useLayoutEffect(() => {
    if (!over) return;
    const { style } = document.documentElement, all = Object.entries({ '--wl-line-ahead': String(LINE_AHEAD[theme]), ...SOFT[theme] });
    for (const [name, value] of all) style.setProperty(name, value);
    return () => { for (const [name] of all) style.removeProperty(name); };
  }, [over, theme]);
  return (
    <BehindContext.Provider value={useMemo(() => ({ drawn, light, thumb, draft, setDraft }), [drawn, light, thumb, draft])}>{children}</BehindContext.Provider>
  );
}
