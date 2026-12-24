// Takes everything beside one element out of reach while it lies over the page.
import { lockOver } from '../overlay/dismiss.ts';

/**
 * Hides all that is not in the card or around it, and what is put into the page later. What is hidden can't take the focus
 * or a press and is not read out, also in the tablet's browser, which does not know `inert`. A field that has
 * the focus loses it: it would go on taking the keys. The answer puts all of it back as it was, with the focus, but not in
 * the tablet, where the sim's keys would then leave the aircraft.
 */
export function coverRest(card: HTMLElement): () => void {
  const root = card.ownerDocument.body, focused = card.ownerDocument.activeElement;
  // What an open list or dialog has put out of reach may hold the card itself.
  const unlock = lockOver();
  const covered = new Map<HTMLElement | SVGElement, { visibility: string; inert: boolean }>(), around: Element[] = [];
  for (let at = card.parentElement; at; at = at.parentElement) {
    around.push(at);
    if (at === root) break;
  }
  const cover = () => {
    for (const parent of around) for (const other of [...parent.children] as (HTMLElement | SVGElement)[]) {
      if (other === card || around.includes(other) || covered.has(other)) continue;
      covered.set(other, { visibility: other.style.visibility, inert: other.hasAttribute('inert') });
      other.style.visibility = 'hidden';
      other.setAttribute('inert', '');
    }
  };
  cover();
  if (focused instanceof HTMLElement && focused !== root && !card.contains(focused)) focused.blur();
  const watch = new MutationObserver(cover);
  for (const parent of around) watch.observe(parent, { childList: true });
  return () => {
    watch.disconnect();
    for (const [other, was] of covered) {
      other.style.visibility = was.visibility;
      if (!was.inert) other.removeAttribute('inert');
    }
    unlock();
    if (!__TABLET__ && focused instanceof HTMLElement && focused !== root && focused.isConnected) focused.focus();
  };
}
