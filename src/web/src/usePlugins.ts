import { useCallback, useEffect, useRef, useState } from 'react';
import type { CataloguePage, Plugin, PluginCatalogue } from './state.ts';
import { asking, learn } from './tools.ts';

/**
 * The plugins as the core has them now: read on opening the page, whenever `watch` changes, and on `read`. Only the newest answer
 * is shown. With `problem` the last read failed, and what `plugins` holds is what an earlier one said. While wayPoint is `lost`
 * nothing is asked: the page says that already, and it is read as soon as wayPoint answers again.
 */
export function usePlugins(get: () => Promise<PluginCatalogue>, watch: string, lost: boolean) {
  const [plugins, setPlugins] = useState<Plugin[] | null>(null);
  const [kept, setKept] = useState<CataloguePage['kept']>();
  const [problem, setProblem] = useState<string | null>(null);
  const asked = useRef(0);
  const read = useCallback(async () => {
    const mine = ++asked.current;
    const turn = asking();
    try {
      const next = await get();
      if (mine !== asked.current) return;
      setPlugins(next.plugins);
      setKept(next.page?.kept);
      learn(next, turn);
      setProblem(null);
    } catch (e) {
      if (mine === asked.current) setProblem((e as Error).message);
    }
  }, [get]);
  useEffect(() => { if (!lost) void read(); }, [read, watch, lost]);
  // An answer that comes after the page is left is nobody's.
  useEffect(() => () => { asked.current++; }, []);
  return { plugins, kept, problem, read };
}
