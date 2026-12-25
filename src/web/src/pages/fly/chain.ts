// A press with another that has to be done first: it goes out only once the core has done that one. While both are on their way it is the one at
// work, and holds every other press of the page.
import { useState } from 'react';
import type { StageButton } from '../../stage/buttons.ts';
import type { SentId } from '../../wire/presses/index.ts';
import type { PageProps } from '../registry.ts';

export interface Chain { send: (b: StageButton) => void; /** The press at work, while a chain runs. */ at: string | null }
export function useChain(actions: PageProps['actions']): Chain {
  const [at, setAt] = useState<string | null>(null), press = actions.press as (id: SentId, args: unknown) => Promise<{ end: string } | undefined>;
  const both = async (first: SentId, b: StageButton) => {
    setAt(b.press);
    try { if ((await press(first, b.args))?.end === 'done') await press(b.press as SentId, b.args); } finally { setAt(null); }
  };
  return { at, send: (b) => void (b.first ? both(b.first, b) : press(b.press as SentId, b.args)) };
}
