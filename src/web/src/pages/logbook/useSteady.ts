// What the pilot presses stays where it is on the screen when something opens, closes or changes its length above it.
import { useLayoutEffect, useReducer, useRef, type RefObject, type SyntheticEvent } from 'react';

/** The handler goes on the block that holds the presses. */
export function useSteady(block: RefObject<HTMLElement | null>): (e: SyntheticEvent) => void {
  const held = useRef<{ button: HTMLElement; top: number } | null>(null), [, drawn] = useReducer((n: number) => n + 1, 0);
  useLayoutEffect(() => {
    const was = held.current, own = block.current, main = own?.closest('main');
    held.current = null;
    if (!was || !own || !main || !was.button.isConnected) return;
    const first = own.firstElementChild as HTMLElement, left = () => was.button.getBoundingClientRect().top - was.top;
    // The room that an earlier press left empty is given back first.
    first.style.minHeight = own.style.minHeight = '';
    main.scrollTop += left();
    // The page has no more to scroll: what became shorter keeps so much of its height.
    const more = left(), short = more < 0 ? first : own;
    if (Math.abs(more) < 1) return;
    short.style.minHeight = `${Math.ceil(short.getBoundingClientRect().height + Math.abs(more))}px`;
    main.scrollTop += left();
  });
  return (e) => {
    const button = (e.target as Element).closest<HTMLElement>('button[aria-pressed]');
    held.current = button && { button, top: button.getBoundingClientRect().top };
    // Drawn with every press, also one that changes nothing: a place is never held until a later drawing.
    if (button) drawn();
  };
}
