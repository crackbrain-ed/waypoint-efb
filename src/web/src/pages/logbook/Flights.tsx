// The flights: the last landings as one line with the chosen one above it, the list, and the history of the network under it.
import { useState } from 'react';
import { chosenOf, countSay, flightRows, howFlights, importedRows, landingsOf, leftOut, line, list, PAGE, words } from '../../stage/logbook.ts';
import { Button } from '../../ui/base/Button.tsx';
import { LeadValue } from '../../ui/base/LeadValue.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { FlightList } from '../../ui/data/FlightList.tsx';
import { TrendLine } from '../../ui/data/TrendLine.tsx';
import { History } from './History.tsx';
import { Measured } from './Measured.tsx';
import type { TabProps } from './tab.ts';

function Landings({ view, open }: Pick<TabProps, 'view' | 'open'>) {
  const landings = landingsOf(view), [picked, pick] = useState<string | null>(null);
  if (!landings) return null;
  // The flight that was chosen may have left the last 20 when another one ended.
  const id = landings.points.some((p) => p.id === picked) ? picked! : landings.first, { say, ...lead } = chosenOf(view, id);
  return (
    <section className="wl-page-logbook__group">
      <div className="wl-page-logbook__lead">
        <LeadValue wire="log.lead" label={lead.label} figure={lead.figure} unit={lead.unit} state={lead.sign ? 'sign' : 'ok'} sign={lead.sign} />
        {say && <div data-v="log.say"><Sentence>{say}</Sentence></div>}
      </div>
      <div className="wl-page-logbook__wide-row" data-v="log.trend"><TrendLine {...line} points={landings.points} value={id} press="log.pick" onPick={pick} onOpen={open} /></div>
    </section>
  );
}

function Imported({ view }: Pick<TabProps, 'view'>) {
  const [shown, setShown] = useState(PAGE), rows = view.imported?.rows ?? [];
  if (!rows.length) return null;
  return (
    <section aria-label={list.imported} data-v="log.imported">
      <FlightList rows={importedRows(rows.slice(0, shown), view.today)} press="log.open" onOpen={() => {}} />
      {rows.length > shown && <Button kind="quiet" press="log.more" onPress={() => setShown(shown + PAGE)}>{list.more}</Button>}
    </section>
  );
}

export default function Flights(props: TabProps) {
  const { view, open, start } = props, left = leftOut(view), none = view.flights === 0;
  const begin = none && <div data-v="log.empty"><Button press="log.start" onPress={start}>{words.none}</Button></div>;
  return (
    <>
      {none && left && <p data-v="log.left">{left}</p>}
      {none ? !view.imported && <div className="wl-page-logbook__group"><Sentence>{words.first}</Sentence>{begin}</div> : <Landings view={view} open={open} />}
      {!none && (
        <section aria-label={list.name}>
          <div className="wl-page-logbook__head"><div><p data-v="log.tabs">{countSay(view)}</p>{left && <p data-v="log.left">{left}</p>}</div><div data-v="log.how"><Measured {...howFlights(view)} /></div></div>
          <div data-v="log.rows"><FlightList rows={flightRows(view)} press="log.open" onOpen={open} /></div>
        </section>
      )}
      <Imported view={view} />
      <History {...props} />
      {view.imported && begin}
    </>
  );
}
