import { useCallback, useState } from 'react';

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
  const [width, setWidth] = useState<number | null>(null);
  const place = useCallback((at: T) => {
    const measure = () => setWidth(at.clientWidth);
    measure();
    return watch(at, measure);
  }, []);
  return [place, width];
}
