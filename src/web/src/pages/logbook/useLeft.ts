import { useLayoutEffect, useRef, useState } from 'react';
import type { TabProps } from './tab.ts';
import { useKept } from './useKept.ts';

/** Back from a flight: the page stands where it was left, with the focus on the press that opened it. `press` is the id of those presses, `pick` that of the drawing, where Enter opens a flight too, `name` is one of its own on the page. */
export function useLeft(open: TabProps['open'], press: string, pick: string, name: string) {
  const page = useRef<HTMLDivElement>(null), [left, leave] = useKept<{ scroll: number; nth: number } | null>(name, null), [drawn, setDrawn] = useState(false);
  const mainOf = () => page.current!.closest('main'), presses = () => [...page.current!.querySelectorAll<HTMLElement>(`[data-press="${press}"]`)];
  // What is drawn by its width knows it only now, and is drawn again with this: a phone's list in place of the table.
  useLayoutEffect(() => setDrawn(true), []);
  useLayoutEffect(() => {
    if (!drawn || !left || !page.current) return;
    leave(null);
    (left.nth < 0 ? page.current.querySelector<HTMLElement>(`[data-press="${pick}"]`) : presses()[left.nth])?.focus({ preventScroll: true });
    const main = mainOf();
    if (main) main.scrollTop = left.scroll;
  }, [drawn]);
  return { page, opens: (id: string) => { leave({ scroll: mainOf()?.scrollTop ?? 0, nth: presses().findIndex((e) => e === document.activeElement) }); open(id); } };
}
