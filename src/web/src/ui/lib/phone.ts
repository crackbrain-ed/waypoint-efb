import { useSyncExternalStore } from 'react';

/** The width at which a page takes its phone's shape, as in the styles. */
const NARROW = '(max-width: 700px)';
/** The height at which a row more puts the last press of a phone out of sight. */
const LOW = '(max-height: 700px)';
/** The heights under which the room of the fullest stage would make the page scroll: the narrower, the more stands under each other. */
const MIDDLE = '(max-width: 900px)', SHORT = ['(max-height: 796px)', '(max-height: 818px)', '(max-height: 676px)'] as const;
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
const useMiddle = use(MIDDLE), [useShortPhone, useShortMiddle, useShortSmall] = SHORT.map(use);
/** Whether the window has no height to keep the room of the fullest stage free over the line. */
export const useShort = () => { const phone = usePhone(), middle = useMiddle(), small = useSmall(), [onPhone, onMiddle, onSmall] = [useShortPhone(), useShortMiddle(), useShortSmall()]; return phone ? onPhone : middle ? onMiddle : small && onSmall; };
