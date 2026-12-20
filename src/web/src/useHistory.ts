// The VATSIM history as the core has it, and the presses on it.
import { useCallback, useEffect, useRef, useState } from 'react';
import type { HistoryState } from './state.ts';

export interface HistoryCalls {
  history: () => Promise<HistoryState>;
  readHistory: () => Promise<HistoryState>;
  /** `preview` is the one that was on the screen. */
  bringIn: (preview: string) => Promise<HistoryState>;
  dropHistory: () => Promise<HistoryState>;
  removeHistory: () => Promise<HistoryState>;
}

export interface History {
  /** Null until the core has answered. */
  state: HistoryState | null;
  problem: string | null;
  /** The last look failed: whether a read still runs is not known. */
  unanswered: boolean;
  read: () => void;
  bringIn: (preview: string) => void;
  drop: () => void;
  remove: () => void;
}

/** `onChanged` runs after sessions were brought in or removed: every figure that counts them is then stale. */
export function useHistory({ history, readHistory, bringIn, dropHistory, removeHistory }: HistoryCalls, onChanged?: () => void): History {
  const [state, setState] = useState<HistoryState | null>(null);
  // A failed look goes when a later one is answered; a refused press stays until the next press.
  const [lost, setLost] = useState<string | null>(null);
  const [refused, setRefused] = useState<string | null>(null);
  const [looks, setLooks] = useState(0);
  // Only the newest answer shows: a look sent before a press can be answered after it.
  const sent = useRef(0);
  const shown = useRef(0);
  const sending = useRef(false);
  const alive = useRef(true);
  useEffect(() => {
    alive.current = true;
    return () => { alive.current = false; };
  }, []);

  const ask = useCallback((call: () => Promise<HistoryState>, failed: (words: string) => void) => {
    const n = ++sent.current;
    return call().then((next) => {
      if (alive.current && n > shown.current) {
        shown.current = n;
        setState(next);
        setLost(null);
      }
      return true;
    }, (e: Error) => {
      if (alive.current && n > shown.current) failed(e.message);
      return false;
    });
  }, []);
  const look = useCallback(() => ask(history, setLost), [ask, history]);

  useEffect(() => { void look(); }, [look]);
  const reading = state?.state === 'reading';
  useEffect(() => {
    if (!reading) return;
    const timer = setTimeout(() => void look().then(() => { if (alive.current) setLooks((n) => n + 1); }), 1000);
    return () => clearTimeout(timer);
  }, [reading, looks, look]);

  const press = (call: () => Promise<HistoryState>, changes = false) => {
    if (sending.current) return;
    sending.current = true;
    setRefused(null);
    void ask(call, setRefused).then((ok) => {
      sending.current = false;
      if (!alive.current) return;
      // A refusal can mean the page shows something that is no longer so.
      if (!ok) void look();
      else if (changes) onChanged?.();
    });
  };

  return {
    state, problem: refused ?? lost, unanswered: lost !== null,
    read: () => press(readHistory),
    bringIn: (preview) => press(() => bringIn(preview), true),
    drop: () => press(dropHistory),
    remove: () => press(removeHistory, true),
  };
}
