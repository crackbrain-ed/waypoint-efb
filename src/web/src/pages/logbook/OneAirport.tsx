// One airport, one press from Airports: its city, how often the pilot landed there, how those landings went, and the taxi times.
import { useLayoutEffect, useMemo, useRef } from 'react';
import { airportOf, words } from '../../stage/insights/airports.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Value } from '../../ui/base/Value.tsx';
import { Bars } from '../../ui/data/Bars.tsx';
import { skylineOf } from '../../ui/lib/skyline.ts';
import { placeOf } from './airportPlace.ts';
import { Measured } from './Measured.tsx';
import type { TabProps } from './tab.ts';
import { useInfo } from './useNames.ts';

export default function OneAirport({ view, code, onSub }: TabProps) {
  const infoOf = useInfo(), airport = useMemo(() => airportOf(view, code, infoOf), [view, code, infoOf]), title = useRef<HTMLHeadingElement>(null);
  // The arrow that was pressed is gone, and the focus with it, or the page has put it on the tab: it goes on at the airport, which is read out then.
  useLayoutEffect(() => { const at = document.activeElement ?? document.body; if (at === document.body || at.matches('[role="tab"]')) title.current?.focus(); }, [code]);
  if (!airport) return null;
  const { figures, taxi } = airport, city = `#${skylineOf(airport.code)}`;
  return (
    <div className="wl-page-logbook">
      <section className="wl-page-logbook__all wl-page-insights__section" aria-labelledby="one-airport">
        <div className="wl-page-insights__head"><div><Button kind="link" icon="chevron-left" press="ap.back" onPress={() => { placeOf(view).back = airport.code; onSub({ tab: 'airports' }); }}>{words.back}</Button></div>{figures.length > 0 && <Measured {...airport.how} />}</div>
        <div className="wl-page-insights-airports__place" data-v="ap.one">
          <svg className="wl-page-insights-airports__city" viewBox="0 0 400 120" aria-hidden="true" focusable="false"><use href={city} xlinkHref={city} width="400" height="120" /></svg>
          <h2 className="wl-page-insights-airports__title" id="one-airport" tabIndex={-1} ref={title}>{airport.code}</h2>
          {airport.name && <p className="wl-page-insights-airports__say">{airport.name}</p>}
          <p className="wl-page-insights__sub">{airport.visits}</p>
          {airport.filed && <p className="wl-page-insights__sub">{airport.filed}</p>}
        </div>
        {figures.length > 0 && (
          <ul className="wl-page-insights-airports__values">
            {figures.map(({ id, note, sign, ...f }) => <li key={id}><Value wire={id === 'g' ? 'ins.g' : 'ap.one.figures'} {...f} state={sign ? 'sign' : 'ok'} sign={sign} />{note && <Note>{note}</Note>}</li>)}
          </ul>
        )}
      </section>
      <section className="wl-page-logbook__all wl-page-insights__section" aria-labelledby="taxi">
        <div className="wl-page-insights__head">
          <h2 className="wl-page-logbook__title" id="taxi">{words.taxi}</h2>
          <Measured {...taxi.how} />
          {taxi.sub && <p className="wl-page-insights__sub">{taxi.sub}</p>}
        </div>
        <div data-v="ap.one.taxi">
          {taxi.ways ? (
            <div className="wl-page-insights-airports__ways">
              {taxi.ways.map(({ title, chart, none }) => <div key={title}><h3 className="wl-page-insights-airports__way">{title}</h3>{chart ? <Bars {...chart} /> : <p className="wl-page-insights__empty">{none}</p>}</div>)}
            </div>
          ) : <p className="wl-page-logbook__quiet">{words.fewTaxi}</p>}
        </div>
      </section>
    </div>
  );
}
const Note = ({ children }: { children: string }) => <p className="wl-page-insights-airports__under">{children}</p>;
