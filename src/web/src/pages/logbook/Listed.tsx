// Flights as a list, the newest first, with the way to more of them and the table to take away: all of them on Flights, some on the page of a set.
import { useContext, useLayoutEffect, useRef, type ReactNode } from 'react';
import { plural } from '../../insights.ts';
import { csvOf } from '../../stage/insights/csv.ts';
import { FIRST, flightRows, list, MORE } from '../../stage/logbook.ts';
import type { LogRow } from '../../state.ts';
import { Button } from '../../ui/base/Button.tsx';
import { FlightList } from '../../ui/data/FlightList.tsx';
import { ToastContext } from '../../useToast.ts';
import type { TabProps } from './tab.ts';
import { useKept } from './useKept.ts';
import { useNames } from './useNames.ts';

export function Listed({ view, flights, title, wire, sub, down }: { flights: readonly LogRow[]; title: string; wire?: string; sub?: ReactNode } & Pick<TabProps, 'view' | 'down'>) {
  const names = useNames(), [kept, setShown] = useKept('flights', FIRST), shown = Math.max(FIRST, kept), rows = useRef<HTMLDivElement>(null), from = useRef<number | null>(null);
  // The button may go with its press: the focus goes to the first flight that came.
  useLayoutEffect(() => { if (from.current !== null) rows.current!.querySelectorAll<HTMLElement>('[data-press="log.open"]')[from.current]?.focus(); from.current = null; }, [shown]);
  const show = useContext(ToastContext), copy = async () => {
    try { await navigator.clipboard.writeText(csvOf(view, flights)); } catch { return show({ title: list.refused, body: '', icon: 'needs-you' }); }
    show({ title: list.copied, body: plural(flights.length, 'flight') });
  };
  return (
    <section className="wl-page-insights__section" aria-labelledby="flights">
      <div className="wl-page-insights__head">
        <h2 className="wl-page-logbook__title" id="flights" data-v={wire}>{title}</h2>
        {/* The sim's tablet and a phone on the home network have no clipboard. */}
        {!__TABLET__ && navigator.clipboard && <Button kind="link" press="log.copy" onPress={() => void copy()}>{list.copy}</Button>}
        {sub}
      </div>
      <div data-v="log.rows" ref={rows}><FlightList rows={flightRows(view, names, shown, flights)} columns={list.columns} press="log.open" onOpen={(flight) => down({ tab: 'logbook', flight })} /></div>
      {flights.length > shown && <div><Button kind="quiet" press="log.older" onPress={() => { from.current = shown; setShown(shown + MORE); }}>{list.more}</Button></div>}
    </section>
  );
}
