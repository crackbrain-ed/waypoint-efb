// The keyboard and a press by accident, for the questions of a flight. F6 goes to the question in front and back; nothing else takes the focus
// there. Where it was in a question that goes, it returns to where it came from. A question that has just come takes no press from a pointer
// that was already on its way to something else; one from the keyboard is meant.
import { useEffect, useLayoutEffect, useRef } from 'react';

/** So long after the questions changed a pointer presses nothing of theirs, in milliseconds. */
export const GUARD_MS = 400;

/** `asks`: what is asked now, another text for another question. `presses`: the ids of the buttons it is answered with, those of its menus too. */
export function useAsked(asks: string, presses: ReadonlySet<string>): void {
  const its = useRef(presses), since = useRef(0), from = useRef<HTMLElement | null>(null), within = useRef(false);
  // Only once it is drawn: a list that goes with its question gives the focus back to a button that is about to go too.
  useLayoutEffect(() => { its.current = presses; });
  const one = (e: EventTarget | null): HTMLElement | null => { const b = e instanceof Element ? e.closest<HTMLElement>('[data-press]') : null; return b && its.current.has(b.dataset.press!) ? b : null; };
  const back = () => {
    within.current = false;
    (from.current?.isConnected ? from.current : document.querySelector<HTMLElement>('main h1'))?.focus();
  };
  useLayoutEffect(() => {
    since.current = Date.now();
    // It went with the focus in it: the browser has it on nothing now.
    if (within.current && (document.activeElement ?? document.body) === document.body) back();
  }, [asks]);
  useEffect(() => {
    const click = (event: MouseEvent) => {
      // A press from the keyboard has no pointer behind it.
      if (event.detail > 0 && Date.now() - since.current < GUARD_MS && one(event.target)) { event.preventDefault(); event.stopPropagation(); }
    };
    const key = (event: KeyboardEvent) => {
      if (event.key !== 'F6') return;
      const free = [...document.querySelectorAll<HTMLButtonElement>('main button[data-press]')].filter((b) => one(b) === b && !b.disabled), its = free[0]?.closest('.wl-app-shell__ask');
      // The links stand before the main button on a PC, and that one is what is asked.
      const button = (b: HTMLElement) => !b.matches('.wl-button--link'), first = free.find((b) => (!its || its.contains(b)) && button(b)) ?? free.find(button) ?? free[0];
      if (!first || first.closest('[inert]')) return;
      event.preventDefault();
      if (one(document.activeElement)) return back();
      from.current = document.activeElement instanceof HTMLElement && document.activeElement !== document.body ? document.activeElement : null;
      first.focus();
    };
    const into = (event: FocusEvent) => { within.current = one(event.target) !== null; };
    // One that is gone, or that can't be pressed while it is on its way, loses the focus and nobody has moved it.
    const out = ({ target, relatedTarget }: FocusEvent) => { if (!relatedTarget && target instanceof HTMLElement && target.isConnected && !target.matches(':disabled') && document.activeElement !== target) within.current = false; };
    document.addEventListener('click', click, true);
    document.addEventListener('keydown', key);
    document.addEventListener('focusin', into);
    document.addEventListener('focusout', out);
    return () => {
      document.removeEventListener('click', click, true);
      document.removeEventListener('keydown', key);
      document.removeEventListener('focusin', into);
      document.removeEventListener('focusout', out);
      // The page is another one, whose title may have the focus already.
      if (within.current) queueMicrotask(() => { if ((document.activeElement ?? document.body) === document.body) back(); });
    };
  }, []);
}
