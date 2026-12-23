import { useEffect } from 'react';
import { asking, learn } from './tools.ts';
import type { PluginCatalogue } from './state.ts';

const AGAIN = 5000;

/**
 * Reads how the tools are drawn as the page opens, after an unlock and each time wayPoint answers again: another wayPoint can have
 * other plugins. While it can't be read the tiles stay as they are, and it is asked again.
 */
export function useCatalogue(get: () => Promise<PluginCatalogue>, lost: boolean, locked: boolean) {
  useEffect(() => {
    if (lost || locked) return;
    let left = false;
    let timer: number | undefined;
    const read = () => {
      const turn = asking();
      get().then((said) => { if (!left) learn(said, turn); }, () => { if (!left) timer = window.setTimeout(read, AGAIN); });
    };
    read();
    return () => {
      left = true;
      window.clearTimeout(timer);
    };
  }, [get, lost, locked]);
}
