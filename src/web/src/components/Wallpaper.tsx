import duskCity from '../../../../design-system/wallpapers/dusk-city.svg';
import aboveTheClouds from '../../../../design-system/wallpapers/above-the-clouds.svg';
import nightApproach from '../../../../design-system/wallpapers/night-approach.svg';
import starsAtCruise from '../../../../design-system/wallpapers/stars-at-cruise.svg';
import goldenCoast from '../../../../design-system/wallpapers/golden-coast.svg';
import chartLines from '../../../../design-system/wallpapers/chart-lines.svg';
import winterDawn from '../../../../design-system/wallpapers/winter-dawn.svg';
import springHills from '../../../../design-system/wallpapers/spring-hills.svg';
import summerCoast from '../../../../design-system/wallpapers/summer-coast.svg';
import autumnHills from '../../../../design-system/wallpapers/autumn-hills.svg';
import { createContext, useEffect, useState } from 'react';
import type { Wallpaper as Shown } from '../state.ts';
import { place, resolve, sceneDataUrl, type Phase } from '../wallpaperAircraft.ts';
import { drawingText, sceneText, slots, types } from '../wallpaperArt.ts';

/** The pictures that ship with wayPoint, as the core names them: empty scenes, in the order of slots.json. */
export const shippedWallpapers = [
  { id: 'dusk-city', name: 'Dusk over the city', src: duskCity },
  { id: 'above-the-clouds', name: 'Above the clouds', src: aboveTheClouds },
  { id: 'night-approach', name: 'Night approach', src: nightApproach },
  { id: 'stars-at-cruise', name: 'Stars at cruise', src: starsAtCruise },
  { id: 'golden-coast', name: 'Golden coast', src: goldenCoast },
  { id: 'chart-lines', name: 'Chart lines', src: chartLines },
  { id: 'winter-dawn', name: 'Winter dawn', src: winterDawn },
  { id: 'spring-hills', name: 'Spring hills', src: springHills },
  { id: 'summer-coast', name: 'Summer coast', src: summerCoast },
  { id: 'autumn-hills', name: 'Autumn hills', src: autumnHills },
];

/** The strength under the slider, before it is saved. */
export const WallpaperContext = createContext<{ preview: number | null; setPreview: (strength: number | null) => void }>({
  preview: null, setPreview: () => {},
});

interface Composed { key: string; url: string }

/** The scene with the booked aircraft in its slot, as a picture URL; null when the art for it is missing. */
export async function compose(id: string, code: string, phase: Phase | undefined): Promise<Composed | null> {
  const slot = slots[id];
  if (!slot) return null;
  const aircraft = resolve(code, types);
  const [scene, drawing] = await Promise.all([sceneText(id), drawingText(aircraft[slot.view === 'plan' ? 'plan' : 'side'].file)]);
  return { key: `${id}|${aircraft.id}|${phase ?? 'slot'}`, url: sceneDataUrl(place({ scene, slot, aircraft, drawing, phase })) };
}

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
