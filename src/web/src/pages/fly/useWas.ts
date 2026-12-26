// What changed on the page of a flight, for as long as it is said (stage/was.ts).
import { useEffect, useRef, useState } from 'react';
import { changes, WAS_MS, watched, type Was } from '../../stage/was.ts';
import type { Told } from '../registry.ts';

export function useWas(told: Told): Was {
  const before = useRef<ReturnType<typeof watched> | null>(null), timers = useRef(new Map<string, ReturnType<typeof setTimeout>>()), [was, setWas] = useState<Was>(new Map());
  useEffect(() => {
    const now = watched(told), found = changes(before.current, now);
    before.current = now;
    if (found.size === 0) return;
    setWas((all) => new Map([...all, ...found]));
    for (const id of found.keys()) {
      clearTimeout(timers.current.get(id));
      timers.current.set(id, setTimeout(() => { timers.current.delete(id); setWas((all) => new Map([...all].filter(([one]) => one !== id))); }, WAS_MS));
    }
  }, [told]);
  useEffect(() => () => timers.current.forEach(clearTimeout), []);
  return was;
}
