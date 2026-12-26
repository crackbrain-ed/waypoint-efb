// The theme of the design system Line, on the root element: Dark or Light from what the pilot chose, else from Windows,
// else Dark. In the tablet's version nothing moves, so it is always in still mode.

export type Theme = 'dark' | 'light';
export type ThemeChoice = Theme | 'windows';

/** The kept choice, or null for anything that is not one of the three words. */
export const themeChoice = (kept: unknown): ThemeChoice | null => (kept === 'dark' || kept === 'light' || kept === 'windows' ? kept : null);

/** Asks whether Windows is set to light; null where the browser can't say. */
function windowsList(): MediaQueryList | null {
  try {
    return typeof window !== 'undefined' && typeof window.matchMedia === 'function' ? window.matchMedia('(prefers-color-scheme: light)') : null;
  } catch {
    return null;
  }
}

/** Sets the theme and keeps it in step with Windows while no theme of its own is chosen. The answer stops that. */
export function setTheme(root: HTMLElement, kept: unknown): () => void {
  if (__TABLET__) root.setAttribute('data-wl-motion', 'still');
  const choice = themeChoice(kept);
  const put = (theme: Theme) => root.setAttribute('data-wl-theme', theme);
  if (choice === 'dark' || choice === 'light') {
    put(choice);
    return () => {};
  }
  const list = windowsList(), follow = () => put(list?.matches ? 'light' : 'dark');
  follow();
  // An older browser may answer without a way to hear of a change.
  list?.addEventListener?.('change', follow);
  return () => list?.removeEventListener?.('change', follow);
}

/** The same for as long as the page is open: another choice is on at once. `listen` tells of a new choice. */
export function followTheme(root: HTMLElement, kept: () => unknown, listen: (told: () => void) => () => void): () => void {
  let now = kept(), stop = setTheme(root, now);
  const end = listen(() => {
    const next = kept();
    if (next === now) return;
    now = next;
    stop();
    stop = setTheme(root, now);
  });
  return () => { end(); stop(); };
}
