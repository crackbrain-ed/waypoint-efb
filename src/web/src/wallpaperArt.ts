import type { Slot, Types } from './wallpaperAircraft.ts';

// The scenes and drawings as text, for composing in the browser. Vite only: the pure composer stays free of it.
const scenes = import.meta.glob<string>('../../../design-system/wallpapers/*.svg', { query: '?raw', import: 'default' });
const drawings = import.meta.glob<string>('../../../design-system/wallpapers/aircraft/*.svg', { query: '?raw', import: 'default' });
const slotFile = import.meta.glob<Record<string, Slot>>('../../../design-system/wallpapers/slots.json', { import: 'default', eager: true });
const typeFile = import.meta.glob<Types>('../../../design-system/wallpapers/aircraft/types.json', { import: 'default', eager: true });

export const slots: Record<string, Slot> = Object.values(slotFile)[0];
export const types: Types = Object.values(typeFile)[0];

const load = (from: Record<string, () => Promise<string>>, path: string, name: string) => {
  const one = from[path];
  return one ? one() : Promise.reject(new Error(`unknown wallpaper art: ${name}`));
};

export const sceneText = (id: string) => load(scenes, `../../../design-system/wallpapers/${id}.svg`, id);
export const drawingText = (file: string) => load(drawings, `../../../design-system/wallpapers/aircraft/${file}`, file);
