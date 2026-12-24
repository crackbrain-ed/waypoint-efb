import { useCallback, useLayoutEffect, useRef, useState } from 'react';

/** One observer for all that is measured. The tablet's browser has none: there the window says when it changes. */
const all = new Map<Element, () => void>();
let observer: ResizeObserver | undefined;

function watch(place: Element, changed: () => void): () => void {
  if (typeof ResizeObserver === 'undefined') {
    window.addEventListener('resize', changed);
    return () => window.removeEventListener('resize', changed);
  }
  observer ??= new ResizeObserver((found) => found.forEach((one) => all.get(one.target)?.()));
  all.set(place, changed);
  observer.observe(place);
  return () => { all.delete(place); observer!.unobserve(place); };
}

/** The width something is drawn in, again only when it has changed; null before it is known. */
export function useWidth<T extends HTMLElement>(): [(place: T) => () => void, number | null] {
  const [width, setWidth] = useState<number | null>(null), at = useRef<T | null>(null), last = useRef<number | null>(null), own = useRef(false);
  /** True when it was another width. */
  const measure = useCallback(() => {
    if (!at.current || at.current.clientWidth === last.current) return false;
    last.current = at.current.clientWidth;
    setWidth(last.current);
    return true;
  }, []);
  const place = useCallback((now: T) => {
    at.current = now;
    measure();
    const leave = watch(now, measure);
    return () => { leave(); at.current = null; };
  }, [measure]);
  // Without an observer something may have been shown, or its column have changed, with any drawing of the page. The drawing
  // that the measuring itself brings about is not measured again: a width that depends on what is drawn makes no loop.
  useLayoutEffect(() => {
    if (typeof ResizeObserver !== 'undefined') return;
    own.current = !own.current && measure();
  });
  return [place, width];
}
