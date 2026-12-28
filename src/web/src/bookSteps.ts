// The steps down in the Logbook, as steps of the browser's history: Back, of the page and of the browser, takes the same one. A tab makes none and takes
// off those that were made, as leaving the Logbook does, so that no Back is left that leads nowhere. App.tsx says where the pilot is.
import { useEffect, useMemo, useRef, useState } from 'react';
import type { Kept, Sub } from './book.ts';
import { bookFrom, bookInto, leftFrom, pageKeyOf, placeFrom, same, stateWith, stepIn, tabOf, type Here } from './bookAddress.ts';

/** The marks of wayPoint's own step in the browser's history: to a plugin's settings, and from Insights to Fly. It stands over the steps of the Logbook. */
export const HOP = { settings: 'waypoint-plugin', start: 'waypoint-idea' } as const;
/** The page wayPoint's own step leads to. Null on any other step. */
export const hopNow = () => (Object.keys(HOP) as (keyof typeof HOP)[]).find((to) => HOP[to] === window.history.state) ?? null;

const stateNow = () => stepIn(window.history.state, window.history.length);
/** After a reload: the step the address stands for. A state that says another place is not trusted. */
const startAt = (addressed: Sub | null): Here => {
  const step = addressed && stateNow();
  return step && same(step.sub, addressed) ? { ...step, sub: addressed } : { sub: addressed ?? { tab: 'logbook' }, depth: 0 };
};

export function useBookSteps(addressed: Sub | null) {
  const [here, setHere] = useState(() => startAt(addressed)), [landed, setLanded] = useState(0);
  const now = useRef(here), kept = useRef<Kept[]>([]);
  // The browser makes a step a little later and tells it then, wayPoint's own as the pilot's. What is asked for meanwhile waits.
  const going = useRef<'own' | 'back' | null>(null), waiting = useRef<(() => void)[]>([]);
  const calls = useMemo(() => {
    const put = (next: Here) => { now.current = next; setHere(next); };
    const run = (act: () => void) => { if (going.current) waiting.current.push(act); else act(); };
    const own = (by: number) => { going.current = 'own'; window.history.go(by); };
    /** Takes off every step that stands, and Settings' own over them. */
    const off = (sub: Sub) => {
      const steps = now.current.depth + (hopNow() ? 1 : 0);
      if (now.current.depth || !same(sub, now.current.sub)) { kept.current = []; put({ sub, depth: 0 }); }
      if (steps) own(-steps);
    };
    const calls = {
      run,
      moving: () => going.current !== null,
      /** A tab, a type or an airport: no step. */
      to: (sub: Sub) => run(() => off(sub)),
      down: (sub: Sub) => run(() => {
        const next = placeFrom(sub), was = now.current;
        if (!next) return off(tabOf(sub));
        if (same(next, was.sub)) return;
        window.history.replaceState(stateWith(window.history.state, { ...was, kept: leftFrom(kept.current[was.depth]) }, true), '');
        put({ sub: next, depth: was.depth + 1, from: was.sub });
        window.history.pushState(stateWith(null, now.current), '', window.location.pathname + bookInto(window.location.search, next) + window.location.hash);
      }),
      beside: (sub: Sub) => run(() => {
        const next = placeFrom(sub), was = now.current;
        if (!next || same(next, was.sub)) return;
        // The same page of another type or range stands as it was left.
        kept.current.splice(was.depth + (pageKeyOf(next) === pageKeyOf(was.sub) ? 1 : 0));
        put({ ...was, sub: next });
      }),
      up: () => {
        // Pressed twice: one step.
        if (going.current === 'back') return;
        run(() => {
          if (!now.current.depth) return off(tabOf(now.current.sub));
          going.current = 'back';
          window.history.back();
        });
      },
      /** The Logbook is left. */
      leave: () => run(() => { kept.current = []; off(now.current.sub); }),
      /** The step of a plugin's settings is no longer needed. */
      hopOff: () => run(() => { if (hopNow()) own(-1); }),
      /** A step made by the browser while no page of the Logbook is open: one that leads nowhere any more is taken off. */
      dead: () => { const step = stateNow(); if (step?.depth) own(-step.depth); },
      /** The place of the step the browser has gone to. `closed` puts an open debrief away: Back has then done its work. */
      follow: (closed: () => boolean) => {
        const step = stateNow(), depth = step?.depth ?? 0, was = now.current;
        if (depth === was.depth) return;
        if (closed() && depth < was.depth) return own(was.depth - depth);
        kept.current.splice(Math.min(depth, was.depth) + 1);
        // After a reload the state alone knows how the page was left.
        if (step?.kept) kept.current[depth] ??= { choices: new Map(step.kept.choices), left: step.kept.left };
        put({ sub: step?.sub ?? bookFrom(window.location.search) ?? tabOf(was.sub), depth, from: depth === was.depth + 1 ? was.sub : step?.from });
      },
      /** The browser tells a step. `pilots`: it was not wayPoint's own. */
      land: (pilots: () => void) => {
        const mine = going.current === 'own';
        going.current = null;
        if (!mine) pilots();
        // Below Settings' own step there may be more after a reload.
        else if ((stateNow()?.depth ?? 0) > now.current.depth) own(now.current.depth - stateNow()!.depth);
        while (!going.current && waiting.current.length) waiting.current.shift()!();
        if (!going.current) setLanded((n) => n + 1);
      },
      /** A reload on the goal or the year opens their tab: the steps to them are taken off. */
      begin: () => {
        const step = addressed && stateNow();
        if (step?.depth && step.sub.page && same({ tab: step.sub.tab }, addressed!)) own(-step.depth);
      },
      depth: () => now.current.depth,
    };
    return calls;
  }, []);
  // Before the address is written: that writes the state too.
  useEffect(calls.begin, []);
  return { ...calls, here, landed, kept: kept.current[here.depth] ??= { choices: new Map() } };
}
