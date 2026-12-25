import { inWindow, Opens } from '../Opens.tsx';
import Cruise from './cruise.tsx';

/** The page of a flight in cruise with the list of a value open: its own first, which is the stage's, then the wind's. A caution is on the page. */
const VALUES: Record<string, string> = { stage: 'air.togo', wind: 'air.wind' };
export const views = Object.keys(VALUES);

export default function Scene({ view = 'stage' }: { view?: string }) {
  return <Opens press={`[data-press="more.value"][data-v="${VALUES[view]}"]`}><Cruise view="flying" /></Opens>;
}

/** The caution can be read whole while a list is open. The page behind is measured in the scene of the page. */
export function check(): string[] {
  const wrong = inWindow(innerWidth <= 700 ? '.wl-bottom-sheet' : '.wl-popover'), words = document.querySelector('.wl-sentence[data-tone="caution"] .wl-sentence__words');
  if (!words) return [...wrong, 'no caution is on the page'];
  const { left, right, top, bottom } = words.getBoundingClientRect(), panel = document.querySelector('.wl-popover, .wl-bottom-sheet')?.getBoundingClientRect();
  if (panel && panel.left < right && panel.right > left && panel.top < bottom && panel.bottom > top) wrong.push('the list covers the caution');
  if (document.querySelector<HTMLElement>('.wl-scrim[data-dim]')?.style.background === '') wrong.push('the caution is dimmed');
  return wrong;
}
