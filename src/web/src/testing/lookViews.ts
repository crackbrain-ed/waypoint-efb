// Settings, Look, by the views of its gallery scene: which picture of the gallery stands for the one that is chosen, and its light, as the page
// measures it there (the scene checks every word against the picture itself).
import type { Ends } from '../stage/behind.ts';
import type { SetupView, Snapshot, Wallpaper } from '../state.ts';

export type Look = Partial<SetupView['wallpaper']>;
/** The id of an own picture. */
export const own = (n: number) => `own-${n}`;
export const wall = (more: Look): SetupView['wallpaper'] => ({ picture: null, strength: 45, tint: 'theme', plainInFlight: false, showAircraft: true, own: [], panelOpacity: 100, showTips: true, reduceMotion: false, ...more });
/** What the core sends with this setup. `flying`: between off blocks and on blocks. */
export function told(snapshot: Snapshot, look: Look, flying = false): Snapshot {
  const now = wall(look), { picture, strength, tint, showAircraft, panelOpacity, showTips, reduceMotion } = now;
  const shown: Wallpaper | undefined = picture === null || (now.plainInFlight && flying) ? undefined : { id: picture, own: now.own.includes(picture), strength, tint, showAircraft };
  return { ...snapshot, wallpaper: shown, look: { panelOpacity, showTips, reduceMotion } };
}

/** The pictures of the gallery (ui/gallery/pictures) and their ends. */
export const LIGHT: Record<string, Ends> = {
  bright: [[211, 219, 223], [244, 246, 247]], dark: [[8, 10, 12], [23, 28, 32]], evening: [[22, 33, 44], [195, 154, 99]], morning: [[63, 107, 78], [159, 192, 220]],
};
export interface LookView { look: Look; /** The gallery's picture for the one that is chosen. */ picture?: keyof typeof LIGHT; device?: boolean; says?: string; reading?: boolean; busy?: string; waits?: string[] }
const six = [1, 2, 3, 4, 5, 6].map(own);
/** A picture is measured once for each id, so each has its own. */
export const lookViews: Record<string, LookView> = {
  sky: { look: {} },
  picture: { look: { picture: 'dusk-city', panelOpacity: 85, tint: 'blue' }, picture: 'evening' },
  bright: { look: { picture: own(1), own: [own(1)], panelOpacity: 85 }, picture: 'bright' },
  dark: { look: { picture: own(2), own: [own(2)], strength: 0, panelOpacity: 70 }, picture: 'dark' },
  six: { look: { own: six }, waits: [own(6)] },
  refused: { look: {}, says: 'The picture is too large: 20 MB at most.' },
  reading: { look: { own: [own(1)] }, reading: true },
  device: { look: { picture: own(3), own: [own(3)], plainInFlight: true }, picture: 'morning', device: true },
};
