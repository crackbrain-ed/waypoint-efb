// The flights: the last landings, the choices that open a set of them, the list with what stood out on each, and the history of the network under it.
import { setOf, withOne } from '../../stage/insights/set.ts';
import { countSay, howFlights, leftOut, listed, words } from '../../stage/logbook.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { Safe } from '../Safe.tsx';
import { History } from './History.tsx';
import { Imported } from './Imported.tsx';
import { Last20 } from './Last20.tsx';
import { Listed } from './Listed.tsx';
import { Measured } from './Measured.tsx';
import { SetPickers } from './SetPickers.tsx';
import type { TabProps } from './tab.ts';

export default function Flights(props: TabProps) {
  const { view, down, start } = props, left = leftOut(view), none = !view.flights && !view.stopped;
  const begin = none && <div data-v="log.empty"><Button press="log.start" onPress={start}>{words.none}</Button></div>;
  return (
    <>
      {none && left && <p data-v="log.left">{left}</p>}
      {none ? !view.imported && <div className="wl-page-logbook__group"><Sentence>{words.first}</Sentence>{begin}</div> : <>{view.flights > 0 && <Safe part="flights.last20"><Last20 view={view} down={down} /></Safe>}<SetPickers conditions={{}} view={view} onPick={(key, value) => value !== null && down({ tab: 'logbook', set: setOf(withOne({}, key, value)) })} /><Safe part="flights.list"><Listed view={view} flights={listed(view)} title={countSay(view)} wire="log.tabs" sub={left && <p className="wl-page-insights__sub" data-v="log.left">{left}</p>} down={down} /></Safe></>}
      <Safe part="flights.imported"><Imported view={view} /></Safe>
      <Safe part="flights.history"><History {...props} /></Safe>
      {view.imported && begin}
      {!none && <div data-v="log.how"><Measured {...howFlights(view)} /></div>}
    </>
  );
}
