import { fileText } from './answer.ts';
import type { Slot, Types } from './wallpaperAircraft.ts';

// The scenes and drawings as text, for composing in the browser. Vite only: the pure composer stays free of it.
const scenes = import.meta.glob<string>('../../../design-system/wallpapers/*.svg', { query: '?raw', import: 'default' });
// The tablet reads its whole script before it draws, so it has only the addresses of the drawings.
const drawings = __TABLET__
  ? import.meta.glob<string>('../../../design-system/wallpapers/aircraft/*.svg', { query: '?url', import: 'default' })
  : import.meta.glob<string>('../../../design-system/wallpapers/aircraft/*.svg', { query: '?raw', import: 'default' });
const slotFile = import.meta.glob<Record<string, Slot>>('../../../design-system/wallpapers/slots.json', { import: 'default', eager: true });
const typeFile = import.meta.glob<Types>('../../../design-system/wallpapers/aircraft/types.json', { import: 'default', eager: true });

export const slots: Record<string, Slot> = Object.values(slotFile)[0];
export const types: Types = Object.values(typeFile)[0];

const load = (from: Record<string, () => Promise<string>>, path: string, name: string) => {
  const one = from[path];
  return one ? one() : Promise.reject(new Error(`unknown wallpaper art: ${name}`));
};

export const sceneText = (id: string) => load(scenes, `../../../design-system/wallpapers/${id}.svg`, id);
export const drawingText = async (file: string) => {
  const art = await load(drawings, `../../../design-system/wallpapers/aircraft/${file}`, file);
  return __TABLET__ ? artOf(art) : art;
};

/** The art the tablet has read or is reading, by its address. */
const read = new Map<string, Promise<string>>();
/** The text of a picture's file. One that did not come, or not whole, is asked for again the next time. */
export function artOf(src: string): Promise<string> {
  const had = read.get(src);
  if (had) return had;
  const now = fileText(src).then((text) => { if (!text || !/^<svg[^>]*>[^]*<\/svg>\s*$/.test(text)) throw new Error('not-loaded'); return text; });
  read.set(src, now);
  now.catch(() => { read.delete(src); });
  return now;
}
