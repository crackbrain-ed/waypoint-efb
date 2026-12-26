import { useSyncExternalStore } from 'react';

/** The width at which a page takes its phone's shape, as in the styles. */
const NARROW = '(max-width: 700px)';
const query = () => window.matchMedia?.(NARROW);
const subscribe = (told: () => void) => {
  const one = query();
  one?.addEventListener('change', told);
  return () => one?.removeEventListener('change', told);
};

/** Whether the window is as narrow as a phone; again when it is turned. */
export const usePhone = () => useSyncExternalStore(subscribe, () => query()?.matches ?? false, () => false);
