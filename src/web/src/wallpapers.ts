import duskCity from '../../../design-system/wallpapers/dusk-city.svg';
import aboveTheClouds from '../../../design-system/wallpapers/above-the-clouds.svg';
import nightApproach from '../../../design-system/wallpapers/night-approach.svg';
import starsAtCruise from '../../../design-system/wallpapers/stars-at-cruise.svg';
import goldenCoast from '../../../design-system/wallpapers/golden-coast.svg';
import chartLines from '../../../design-system/wallpapers/chart-lines.svg';
import winterDawn from '../../../design-system/wallpapers/winter-dawn.svg';
import springHills from '../../../design-system/wallpapers/spring-hills.svg';
import summerCoast from '../../../design-system/wallpapers/summer-coast.svg';
import autumnHills from '../../../design-system/wallpapers/autumn-hills.svg';
import { place, resolve, sceneDataUrl, type Phase } from './wallpaperAircraft.ts';
import { artOf, drawingText, sceneText, slots, types } from './wallpaperArt.ts';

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

/** A scene's text out of the file that shows it. */
async function sceneFile(id: string): Promise<string> {
  const src = shippedWallpapers.find((w) => w.id === id)?.src;
  if (!src) throw new Error('not-loaded');
  return artOf(src);
}

export interface Composed { key: string; url: string }

/** The scene with the booked aircraft in its slot, as a picture URL; null when the art for it is missing. */
export async function compose(id: string, code: string, phase: Phase | undefined): Promise<Composed | null> {
  const slot = slots[id];
  if (!slot) return null;
  const aircraft = resolve(code, types);
  // The tablet reads its whole script before it draws, so the scenes are not in it.
  const [scene, drawing] = await Promise.all([__TABLET__ ? sceneFile(id) : sceneText(id), drawingText(aircraft[slot.view === 'plan' ? 'plan' : 'side'].file)]);
  return { key: `${id}|${aircraft.id}|${phase ?? 'slot'}`, url: sceneDataUrl(place({ scene, slot, aircraft, drawing, phase })) };
}
