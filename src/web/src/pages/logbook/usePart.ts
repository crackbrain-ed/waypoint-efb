import { useEffect, useState, type ComponentType } from 'react';
import { LONGEST } from '../../startPicture.ts';
import type { Part } from '../registry.ts';
import type { TabProps } from './tab.ts';

type Entry = Part<TabProps>;
const loaded = new Map<Entry['load'], ComponentType<TabProps>>();
/** The code of a part comes when it is first shown. `why`: it did not come, or is not there after as long as a page has. */
export function usePart(entry: Entry): { Part: ComponentType<TabProps> | undefined; why: 'failed' | 'late' | null } {
  const [, seen] = useState(0), [without, setWithout] = useState<{ entry: Entry; why: 'failed' | 'late' } | null>(null);
  useEffect(() => {
    if (loaded.has(entry.load)) return;
    let gone = false;
    const late = window.setTimeout(() => setWithout({ entry, why: 'late' }), LONGEST);
    entry.load().then((m) => { loaded.set(entry.load, m.default); if (!gone) seen((n) => n + 1); }, () => { if (!gone) setWithout({ entry, why: 'failed' }); }).finally(() => window.clearTimeout(late));
    return () => { gone = true; window.clearTimeout(late); };
  }, [entry]);
  const Part = loaded.get(entry.load);
  return { Part, why: !Part && without?.entry === entry ? without.why : null };
}
