import { useEffect, useLayoutEffect, useState, type RefObject } from 'react';
import type { Room } from './place.ts';

const NONE: Room & { rail: number } = { width: 0, height: 0, axis: 0, rail: 0 };

/** The room of a drawing behind the foot, measured again when the window or the page changes. It goes on behind the places at the left; the axes and the free middle are the page's. */
export function useRoom(at: RefObject<Element | null>) {
  const [room, setRoom] = useState(NONE);
  const measure = () => {
    const place = at.current?.parentElement;
    if (!place) return;
    const token = (name: string) => parseFloat(window.getComputedStyle(place).getPropertyValue(name)) || 0, rail = window.innerWidth > 700 ? token('--wl-size-rail') : 0;
    const now = { width: Math.max(0, place.clientWidth - rail), height: place.clientHeight, axis: token('--wl-size-axis'), rail };
    setRoom((was) => (was.width === now.width && was.height === now.height && was.axis === now.axis && was.rail === now.rail ? was : now));
  };
  useLayoutEffect(measure);
  useEffect(() => { window.addEventListener('resize', measure); return () => window.removeEventListener('resize', measure); }, []);
  return room;
}
