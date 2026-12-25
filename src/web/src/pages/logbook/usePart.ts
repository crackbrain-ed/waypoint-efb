import { useEffect, useState, type ComponentType } from 'react';
import type { Part } from '../registry.ts';
import type { TabProps } from './tab.ts';

type Entry = Part<TabProps>;
const loaded = new Map<Entry['load'], ComponentType<TabProps>>();
/** The code of a part comes when it is first shown. Undefined until then, null where it did not come. */
export function usePart(entry: Entry | undefined): ComponentType<TabProps> | null | undefined {
  const [, seen] = useState(0), [failed, setFailed] = useState<Entry | null>(null);
  useEffect(() => {
    if (!entry || loaded.has(entry.load)) return;
    let gone = false;
    entry.load().then((m) => { loaded.set(entry.load, m.default); if (!gone) seen((n) => n + 1); }, () => { if (!gone) setFailed(entry); });
    return () => { gone = true; };
  }, [entry]);
  return !entry || failed === entry ? null : loaded.get(entry.load);
}
