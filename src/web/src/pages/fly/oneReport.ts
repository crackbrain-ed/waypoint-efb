import { useRef } from 'react';

/** The next open report comes to the same place: the second click of a double click is not an answer for it. */
export function useOneReport(): (flight: string) => boolean {
  const last = useRef<{ flight: string; at: number } | null>(null);
  return (flight) => {
    if (last.current && last.current.flight !== flight && Math.abs(Date.now() - last.current.at) < 700) return false;
    last.current = { flight, at: Date.now() };
    return true;
  };
}
