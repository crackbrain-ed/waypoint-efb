import { useSyncExternalStore } from 'react';

/** The width at which a page takes its phone's shape, as in the styles. */
const NARROW = '(max-width: 700px)';
/** The height at which a row more puts the last press of a phone out of sight. */
const LOW = '(max-height: 700px)';
const SHORT = '(max-height: 796px)';
/** The width at which the head has no room for the ways out. */
const HEAD = '(max-width: 1000px)';
/** The window of a small PC, where a long list of small steps would push the weather out of it. */
const SMALL = '(max-width: 1160px)', FLAT = '(max-height: 900px)';
const use = (media: string) => {
  const query = () => window.matchMedia?.(media);
  const subscribe = (told: () => void) => {
    const one = query();
    one?.addEventListener('change', told);
    return () => one?.removeEventListener('change', told);
  };
  return () => useSyncExternalStore(subscribe, () => query()?.matches ?? false, () => false);
};

/** Whether the window is as narrow as a phone; again when it is turned. */
export const usePhone = use(NARROW);
const useSmall = use(SMALL), useFlat = use(FLAT);
export const useSmallPc = () => { const phone = usePhone(), small = useSmall(), flat = useFlat(); return !phone && small && flat; };
/** Whether the ways out stand in the menu of the online state and not in the head. Both places ask here, so that they are always in one of the two. */
export const useOutsInMenu = use(HEAD);
const useLow = use(LOW);
/** Whether that phone is low as well. */
export const useLowPhone = () => { const phone = usePhone(), low = useLow(); return phone && low; };
const useShort = use(SHORT);
/** Whether a phone has no height to keep the room of the fullest stage free over the line. */
export const useShortPhone = () => { const phone = usePhone(), short = useShort(); return phone && short; };
