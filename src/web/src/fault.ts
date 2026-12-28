// What wayPoint's own log is told when a part of the page can't be drawn: the part, the kind of fault and its place in wayPoint's own file.
import { createContext } from 'react';

export interface PageFault { part: string; kind: string; at: string | null }

/** Null, as in the tests and the gallery: a fault is not held and stays a failure. */
export const FaultContext = createContext<((fault: PageFault) => void) | null>(null);

/** The words of the error stay here: they can name what is in a flight. */
export function faultOf(part: string, error: unknown): PageFault {
  const { name, stack } = error instanceof Error ? error : { name: '', stack: '' };
  const frame = stack?.split('\n').find((line) => /^\s*at /.test(line)), at = /\/([\w-]+\.js:\d+:\d+)/.exec(frame ?? '');
  return { part, kind: /^[A-Z][A-Za-z]{2,30}$/.test(name) ? name : Error.name, at: at?.[1] ?? null };
}
