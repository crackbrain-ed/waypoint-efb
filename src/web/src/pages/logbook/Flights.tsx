// The flights: the last landings, the list with what stood out on each, and the history of the network under it.
import { useContext, useLayoutEffect, useRef } from 'react';
import { csvOf } from '../../stage/insights/csv.ts';
import { countSay, FIRST, flightRows, howFlights, leftOut, list, MORE, words } from '../../stage/logbook.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { FlightList } from '../../ui/data/FlightList.tsx';
import { ToastContext } from '../../useToast.ts';
import { History } from './History.tsx';
import { Imported } from './Imported.tsx';
import { Last20 } from './Last20.tsx';
import { Measured } from './Measured.tsx';
import type { TabProps } from './tab.ts';
import { useKept } from './useKept.ts';
import { useNames } from './useNames.ts';

function Listed({ view, down }: Pick<TabProps, 'view' | 'down'>) {
  const names = useNames(), left = leftOut(view), [kept, setShown] = useKept('flights', FIRST), shown = Math.max(FIRST, kept), rows = useRef<HTMLDivElement>(null), from = useRef<number | null>(null);
  // The button may go with its press: the focus goes to the first flight that came.
  useLayoutEffect(() => { if (from.current !== null) rows.current!.querySelectorAll<HTMLElement>('[data-press="log.open"]')[from.current]?.focus(); from.current = null; }, [shown]);
  const show = useContext(ToastContext), copy = async () => {
    // A clipboard that refuses says nothing: "Copied" would be untrue.
    try { await navigator.clipboard.writeText(csvOf(view)); } catch { return; }
    show({ title: list.copied, body: countSay(view) });
  };
  return (
    <section className="wl-page-insights__section" aria-labelledby="flights">
      <div className="wl-page-insights__head">
        <h2 className="wl-page-logbook__title" id="flights" data-v="log.tabs">{countSay(view)}</h2>
        {/* The sim's tablet and a phone on the home network have no clipboard. */}
        {!__TABLET__ && navigator.clipboard && <Button kind="link" press="log.copy" onPress={() => void copy()}>{list.copy}</Button>}
        {left && <p className="wl-page-insights__sub" data-v="log.left">{left}</p>}
      </div>
      <div data-v="log.rows" ref={rows}><FlightList rows={flightRows(view, names, shown)} columns={list.columns} press="log.open" onOpen={(flight) => down({ tab: 'logbook', flight })} /></div>
      {view.logbook.length > shown && <div><Button kind="quiet" press="log.older" onPress={() => { from.current = shown; setShown(shown + MORE); }}>{list.more}</Button></div>}
    </section>
  );
}

export default function Flights(props: TabProps) {
  const { view, down, start } = props, left = leftOut(view), none = view.flights === 0;
  const begin = none && <div data-v="log.empty"><Button press="log.start" onPress={start}>{words.none}</Button></div>;
  return (
    <>
      {none && left && <p data-v="log.left">{left}</p>}
      {none ? !view.imported && <div className="wl-page-logbook__group"><Sentence>{words.first}</Sentence>{begin}</div> : <><Last20 view={view} down={down} /><Listed view={view} down={down} /></>}
      <Imported view={view} />
      <History {...props} />
      {view.imported && begin}
      {!none && <div data-v="log.how"><Measured {...howFlights(view)} /></div>}
    </>
  );
}
