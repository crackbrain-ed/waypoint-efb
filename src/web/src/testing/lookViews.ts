// Settings, Look, by the views of its gallery scene: which picture of the gallery stands for the one that is chosen, and its light, as the page
// measures it there (the scene checks every word against the picture itself).
import type { Ends } from '../stage/behind.ts';
import { own, type Look } from './look.ts';

/** The pictures of the gallery (ui/gallery/pictures) and their ends. */
export const LIGHT: Record<string, Ends> = {
  bright: [[211, 219, 223], [244, 246, 247]], dark: [[8, 10, 12], [23, 28, 32]], evening: [[22, 33, 44], [167, 138, 99]], morning: [[63, 107, 78], [159, 192, 220]],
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
