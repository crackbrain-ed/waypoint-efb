import { useCallback, useEffect, useRef, useState } from 'react';
import type { Plugin, PluginCatalogue } from './state.ts';

/** The plugins as the core has them now: read on opening the page, whenever `watch` changes, and on `read`. Only the newest answer is shown. */
export function usePlugins(get: () => Promise<PluginCatalogue>, watch: string) {
  const [plugins, setPlugins] = useState<Plugin[] | null>(null);
  const [problem, setProblem] = useState<string | null>(null);
  const asked = useRef(0);
  const read = useCallback(async () => {
    const mine = ++asked.current;
    try {
      const next = await get();
      if (mine !== asked.current) return;
      setPlugins(next.plugins);
      setProblem(null);
    } catch (e) {
      if (mine === asked.current) setProblem((e as Error).message);
    }
  }, [get]);
  useEffect(() => { void read(); }, [read, watch]);
  return { plugins, problem, read };
}
