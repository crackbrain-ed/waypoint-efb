// What the Settings page holds: the setup and the plugins as the core said them last, what is being saved, and what became of it. A control
// shows only what was read. After each change both are read again, so the row changes in one go.
import { useCallback, useEffect, useRef, useState } from 'react';
import { UNCHANGED } from '../../phrases.ts';
import { watched } from '../../stage/plugins.ts';
import type { PluginCatalogue, SetupView } from '../../state.ts';
import type { Outcome } from '../../wire/actions.ts';
import type { ArgsOf } from '../../wire/presses/index.ts';
import type { PageProps } from '../registry.ts';

/** What was read last, at the time the change goes out. */
export interface Now { view: SetupView; catalogue: PluginCatalogue | null }
type HistoryChoice = ArgsOf<'hist.question.change'>[0]['history'];
type Send = (now: Now, history?: HistoryChoice) => Promise<Outcome<unknown>>;
export interface Said { key: string; text: string }
export interface Held {
  view: SetupView | null;
  catalogue: PluginCatalogue | null;
  /** Why the last reading failed. */
  problem: { setup: string | null; plugins: string | null };
  /** The rows whose change is on its way, by their key. */
  busy: ReadonlySet<string>;
  /** Why the last change was not made, at its row. */
  said: Said | null;
  /** The row that was saved last. */
  done: string | null;
  /** The row whose change the pilot took back in the question. */
  kept: string | null;
  /** Open while the core asks what becomes of the imported history. */
  answer: ((choice: HistoryChoice | null) => void) | null;
  /** A change of the setup. One at a time: the next one waits, and goes out with the version the last one left. */
  save: (key: string, send: Send) => Promise<void>;
  /** Any other press of a row. */
  run: (key: string, going: Promise<Outcome<unknown>>) => Promise<void>;
  read: (what: 'setup' | 'plugins') => void;
  /** The row a press of the page led to last. */
  led: Led | null;
  lead: (to: Led) => void;
}
interface Led { group: 'accounts' | 'plugins'; plugin: string }

const wordsOf = (out: Outcome<unknown>): string | null => (out.end === 'refused' ? out.says : out.end === 'lost' ? UNCHANGED : out.end === 'dropped' ? 'wayPoint is still at another change. Nothing was changed.'
  : out.end === 'notHere' ? 'Change this on the PC.' : null);

export function useHeld({ told, lost, actions }: Pick<PageProps, 'told' | 'lost' | 'actions'>): Held {
  const [view, setView] = useState<SetupView | null>(null), [catalogue, setCatalogue] = useState<PluginCatalogue | null>(null);
  const [problem, setProblem] = useState<Held['problem']>({ setup: null, plugins: null });
  const [state, setState] = useState<{ busy: readonly string[]; said: Said | null; done: string | null; kept: string | null }>({ busy: [], said: null, done: null, kept: null });
  const [answer, setAnswer] = useState<Held['answer']>(null), [led, lead] = useState<Led | null>(null);
  const held = useRef<SetupView | null>(null), list = useRef<PluginCatalogue | null>(null), turn = useRef(0), gone = useRef(false), last = useRef<Promise<void>>(Promise.resolve());
  /** The newest reading of each, and how many answers of a change have brought a setup of their own. */
  const newest = useRef<Record<'setup' | 'plugins', Promise<void> | null>>({ setup: null, plugins: null }), brought = useRef(0);
  useEffect(() => {
    gone.current = false;
    return () => { gone.current = true; };
  }, []);

  const take = useCallback((next: SetupView) => {
    held.current = next;
    setView(next);
  }, []);
  // An answer that comes after the page is left is nobody's, and of two only the newer one counts (actions.ts). A reading that is overtaken
  // ends with the one that overtook it: who waits for it sees an answer that is newer than the wait.
  const reading = useCallback((what: 'setup' | 'plugins', read: () => Promise<Outcome<unknown>>) => {
    const mine: Promise<void> = read().then((out) => {
      if (gone.current) return;
      if (out.end === 'overtaken' && newest.current[what] !== mine) return newest.current[what]!;
      if (out.end === 'done' || out.end === 'refused') setProblem((now) => ({ ...now, [what]: out.end === 'refused' ? out.says : null }));
    });
    newest.current[what] = mine;
    return mine;
  }, []);
  const readSetup = useCallback(() => reading('setup', async () => {
    const before = brought.current, out = await actions.press('set.read', { turn: ++turn.current });
    // The answer of a change that came meanwhile is the newer one.
    if (out.end === 'done' && !gone.current && before === brought.current) take(out.answer);
    return out;
  }), [actions, reading, take]);
  const readPlugins = useCallback(() => reading('plugins', async () => {
    const out = await actions.press('plg.read', { turn: ++turn.current });
    if (out.end === 'done' && !gone.current) {
      list.current = out.answer;
      setCatalogue(out.answer);
    }
    return out;
  }), [actions, reading]);
  const { sessions, switches } = watched(told);
  useEffect(() => { if (!lost) void readSetup(); }, [lost, switches, readSetup]);
  useEffect(() => { if (!lost) void readPlugins(); }, [lost, sessions, switches, readPlugins]);

  const begin = (key: string) => setState((now) => ({ busy: [...now.busy, key], said: null, done: null, kept: null }));
  const end = (key: string, out: Outcome<unknown>, kept = false) => {
    if (gone.current) return;
    const text = kept ? null : wordsOf(out);
    setState((now) => {
      const at = now.busy.indexOf(key);
      return { busy: now.busy.filter((_, i) => i !== at), said: text === null ? now.said : { key, text }, done: out.end === 'done' ? key : now.done, kept: kept ? key : now.kept };
    });
  };

  const change = async (key: string, send: Send) => {
    if (gone.current) return;
    if (!held.current) return end(key, { end: 'lost' });
    const now = (): Now => ({ view: held.current!, catalogue: list.current });
    let out = await send(now()), kept = false;
    if (out.end === 'refused' && out.code === 'history-question' && !gone.current) {
      const choice = await new Promise<HistoryChoice | null>((ok) => setAnswer(() => ok));
      setAnswer(null);
      if (choice) out = await send(now(), choice);
      else kept = true;
    }
    if (gone.current) return;
    const said = out.end === 'done' ? out.answer as Partial<SetupView> | null : null;
    // A plugin's own route may answer with the plugins. A refused change can mean the page shows a setup the core has since changed.
    if (said && Array.isArray(said.scenarios)) {
      brought.current++;
      take(said as SetupView);
    } else if (!kept) await readSetup();
    if (!kept) await readPlugins();
    end(key, out, kept);
  };
  const save = (key: string, send: Send) => {
    begin(key);
    const next = () => change(key, send);
    last.current = last.current.then(next, next);
    return last.current;
  };
  const run = async (key: string, going: Promise<Outcome<unknown>>) => {
    begin(key);
    end(key, await going);
  };
  return {
    view, catalogue, problem, busy: new Set(state.busy), said: state.said, done: state.done, kept: state.kept, answer, save, run, led, lead,
    read: (what) => void (what === 'setup' ? readSetup() : readPlugins()),
  };
}
