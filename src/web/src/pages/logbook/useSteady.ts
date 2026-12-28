// What the pilot presses stays where it is on the screen when something opens, closes or changes its length above it.
import { useLayoutEffect, useReducer, useRef, type RefObject } from 'react';

/** The answer goes on the block that holds the presses, or is given what was pressed. `waits`: what a press brings is still being read, and the block keeps its height until then. */
export function useSteady(block: RefObject<HTMLElement | null>, waits = false): (e: { target: EventTarget }) => void {
  const held = useRef<{ button: HTMLElement; top: number; high: number; at?: number } | null>(null), [, drawn] = useReducer((n: number) => n + 1, 0);
  useLayoutEffect(() => {
    const was = held.current, own = block.current, main = own?.closest('main');
    if (!waits) held.current = null;
    if (!was || !own || !main || !was.button.isConnected) return;
    // The pilot has scrolled while it was read.
    if (was.at !== undefined) was.top += was.at - main.scrollTop;
    const first = own.firstElementChild as HTMLElement, left = () => was.button.getBoundingClientRect().top - was.top;
    // The room that an earlier press left empty is given back first.
    for (const one of [first, own]) { one.style.minHeight = ''; if (!one.getAttribute('style')) one.removeAttribute('style'); }
    if (waits) own.style.minHeight = `${was.high}px`;
    main.scrollTop += left();
    was.at = main.scrollTop;
    if (waits) return;
    // The page has no more to scroll: what became shorter keeps so much of its height.
    const more = left(), short = more < 0 ? first : own;
    if (Math.abs(more) < 1) return;
    short.style.minHeight = `${Math.ceil(short.getBoundingClientRect().height + Math.abs(more))}px`;
    main.scrollTop += left();
  });
  return (e) => {
    const button = (e.target as Element).closest<HTMLElement>('button[aria-pressed], button[aria-expanded]');
    held.current = button && { button, top: button.getBoundingClientRect().top, high: block.current!.getBoundingClientRect().height };
    // Drawn with every press, also one that changes nothing: a place is never held until a later drawing.
    if (button) drawn();
  };
}
