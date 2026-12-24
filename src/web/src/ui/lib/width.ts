import { useEffect, useLayoutEffect, useRef, useState, type RefObject } from 'react';

/** The width something is drawn in, again after the window has changed; 0 before it is known. */
export function useWidth<T extends HTMLElement>(): [RefObject<T | null>, number] {
  const place = useRef<T>(null), [width, setWidth] = useState(0);
  const measure = () => { if (place.current) setWidth(place.current.clientWidth); };
  useLayoutEffect(measure);
  useEffect(() => { window.addEventListener('resize', measure); return () => window.removeEventListener('resize', measure); }, []);
  return [place, width];
}
