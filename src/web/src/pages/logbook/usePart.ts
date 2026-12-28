import { useEffect, useState, type ComponentType } from 'react';
import { LONGEST } from '../../startPicture.ts';
import type { Part } from '../registry.ts';

const loaded = new Map<unknown, unknown>();
/** The code of a part comes when it is first shown. `why`: it did not come, or is not there after as long as a page has. */
export function usePart<Props>(entry: Part<Props>): { Part: ComponentType<Props> | undefined; why: 'failed' | 'late' | null } {
  const [, seen] = useState(0), [without, setWithout] = useState<{ entry: Part<Props>; why: 'failed' | 'late' } | null>(null);
  useEffect(() => {
    if (loaded.has(entry.load)) return;
    let gone = false;
    const late = window.setTimeout(() => setWithout({ entry, why: 'late' }), LONGEST);
    entry.load().then((m) => { loaded.set(entry.load, m.default); if (!gone) seen((n) => n + 1); }, () => { if (!gone) setWithout({ entry, why: 'failed' }); }).finally(() => window.clearTimeout(late));
    return () => { gone = true; window.clearTimeout(late); };
  }, [entry]);
  const Part = loaded.get(entry.load) as ComponentType<Props> | undefined;
  return { Part, why: !Part && without?.entry === entry ? without.why : null };
}
