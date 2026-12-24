import { createElement, useLayoutEffect, useRef, type ReactNode, type RefObject } from 'react';
import { createPortal } from 'react-dom';
import { opened, whence, type Open } from './dismiss.ts';
import { onTop } from './layer.ts';

/** At the end of the page, beside everything it lies over: nothing there clips it, and the last one opened is the last one drawn. */
export const over = (what: ReactNode) => createPortal(createElement('div', { className: 'wl-root' }, what), document.body);

/** The wheel moves what is open and never the page behind: what can scroll in the box, else nothing. */
function still(e: WheelEvent) {
  for (let at = e.target as Element | null; at && at !== e.currentTarget; at = at.parentElement) if (scrolls(at)) return;
  if (!e.ctrlKey && !scrolls(e.currentTarget as Element)) e.preventDefault();
}
const scrolls = (e: Element) => e.scrollHeight > e.clientHeight && /auto|scroll/.test(getComputedStyle(e).overflowY);

export interface Overlay {
  box: RefObject<HTMLElement | null>;
  scrim: RefObject<HTMLElement | null>;
  onClose?: () => void;
  light?: boolean;
  leaves?: boolean;
  /** What opened it. Without it the focus goes back to where it was. */
  anchor?: RefObject<HTMLElement | null>;
  /** Places it, after it is shown and after every change. */
  place?: () => void;
  /** What takes the focus first: else what is marked with `data-first`, else the box itself. */
  first?: (box: HTMLElement) => HTMLElement | null | undefined;
}

/** What every part that lies over the page does while it is there: it is on top, holds the focus and the keys, and gives the focus back. */
export function useOverlay(now: Overlay) {
  const latest = useRef(now), shown = useRef(false);
  latest.current = now;
  useLayoutEffect(() => {
    const { box: { current }, scrim, light = false, anchor } = latest.current, box = current!, from = whence();
    const back = () => { const to = anchor?.current ?? from; return to?.isConnected ? to : null; };
    const one: Open = { box, light, back, leaves: () => latest.current.leaves ?? false, close: () => latest.current.onClose?.() };
    const down = [scrim.current && onTop(scrim.current), onTop(box)], away = opened(one);
    const both = [scrim.current, box];
    both.forEach((one) => one?.addEventListener('wheel', still, { passive: false }));
    shown.current = true;
    latest.current.place?.();
    (latest.current.first?.(box) ?? box.querySelector<HTMLElement>('[data-first]') ?? box).focus({ preventScroll: true });
    return () => {
      // Whoever moved the focus somewhere else meant it.
      const at = document.activeElement, ours = !at || at === document.body || box.contains(at);
      shown.current = false;
      away();
      down.forEach((hide) => hide && hide());
      if (ours) back()?.focus({ preventScroll: true });
    };
  }, []);
  useLayoutEffect(() => { if (shown.current) latest.current.place?.(); });
}
