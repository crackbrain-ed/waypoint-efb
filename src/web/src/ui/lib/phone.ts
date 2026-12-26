import { useSyncExternalStore } from 'react';

/** The width at which a page takes its phone's shape, as in the styles. */
const NARROW = '(max-width: 700px)';
/** The height at which a row more puts the last press of a phone out of sight. */
const LOW = '(max-height: 700px)';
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
const useLow = use(LOW);
/** Whether that phone is low as well. */
export const useLowPhone = () => { const phone = usePhone(), low = useLow(); return phone && low; };
