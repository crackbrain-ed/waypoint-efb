import { createContext, useEffect, useState } from 'react';
import type { Wallpaper as Shown } from '../state.ts';
import type { Phase } from '../wallpaperAircraft.ts';
import { compose, shippedWallpapers, type Composed } from '../wallpapers.ts';

export { compose, shippedWallpapers };

/** The strength under the slider, before it is saved. */
export const WallpaperContext = createContext<{ preview: number | null; setPreview: (strength: number | null) => void }>({
  preview: null, setPreview: () => {},
});

/** The picture behind every screen; nothing without one, or while an own one is not loaded. The booked aircraft is drawn into a shipped scene only. */
export function Wallpaper({ shown, ownUrl, aircraft, composer = compose }: { shown: Shown | undefined; ownUrl?: string; aircraft?: { code: string; phase?: Phase } | null; composer?: typeof compose }) {
  const [layers, setLayers] = useState<{ current: Composed | null; under: Composed | null }>({ current: null, under: null });
  const scene = shown && !shown.own ? shown.id : null;
  const code = scene && aircraft ? aircraft.code : null;
  const phase = aircraft?.phase;
  useEffect(() => {
    if (scene === null || code === null) {
      setLayers((now) => (now.current || now.under ? { current: null, under: null } : now));
      return;
    }
    // A load that settles after its inputs changed is dropped; one that fails leaves the empty scene.
    let stale = false;
    composer(scene, code, phase).then((next) => {
      if (stale || !next) return;
      setLayers((now) => (now.current?.key === next.key ? now : { current: next, under: now.current }));
    }, () => {});
    return () => { stale = true; };
  }, [scene, code, phase, composer]);

  const src = shown && (shown.own ? ownUrl : shippedWallpapers.find((w) => w.id === shown.id)?.src);
  if (!shown || !src) return null;
  const drawn = scene !== null && code !== null;
  // A composite of another scene is never shown over this one, whether or not the new load has settled.
  const ofScene = (l: Composed | null) => (drawn && l && l.key.startsWith(`${scene}|`) ? l : null);
  const under = ofScene(layers.under);
  const current = ofScene(layers.current);
  return (
    <div className="wp-wallpaper" aria-hidden="true">
      <img alt="" src={src} />
      {under && <img alt="" className="wp-wallpaper__aircraft wp-wallpaper__aircraft--under" src={under.url} />}
      {current && <img alt="" className="wp-wallpaper__aircraft" key={current.key} src={current.url} />}
      <div className="wp-wallpaper__tint" data-tint={shown.tint} style={{ opacity: shown.strength / 100 }} />
    </div>
  );
}
