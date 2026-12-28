// One airport, one press from Airports: its city, how often the pilot landed there, how those landings went, where on the runway, each of them,
// and the taxi times.
import { useLayoutEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import { airportOf, FEW, tables, words, type AirportPage } from '../../stage/insights/airports.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Value } from '../../ui/base/Value.tsx';
import { Bars } from '../../ui/data/Bars.tsx';
import { FigureTable } from '../../ui/data/FigureTable.tsx';
import { chosenOn, RunwayView } from '../../ui/data/RunwayView.tsx';
import { WindRose } from '../../ui/weather/WindRose.tsx';
import { skylineOf } from '../../ui/lib/skyline.ts';
import { All } from './Airports.tsx';
import { placeOf } from './airportPlace.ts';
import { Safe } from '../Safe.tsx';
import { Measured } from './Measured.tsx';
import type { TabProps } from './tab.ts';
import { useKept, useReading } from './useKept.ts';
import { useInfo } from './useNames.ts';
import { drawnWays, Ways } from './Ways.tsx';

type Open = { open: (flight: string) => void };
function Runway({ sub, chart, note, how, open, onChosen }: NonNullable<AirportPage['runway']> & Open & { onChosen: (id: string | null) => void }) {
  // The drawing chooses the newest first.
  const [picked, pick] = useKept('ap.runway', '');
  // Told only while it is drawn: where this part has failed, the winds keep their own way on.
  useLayoutEffect(() => { onChosen(chart && chosenOn(chart.landings, picked)); return () => onChosen(null); }, [chart, picked, onChosen]);
  return (
    <section className="wl-page-logbook__all wl-page-insights__section" aria-labelledby="on-runway">
      <div className="wl-page-insights__head">
        <h2 className="wl-page-logbook__title" id="on-runway">{words.runway}</h2>
        <Measured {...how} />
        {sub && <p className="wl-page-insights__sub">{sub}</p>}
      </div>
      {chart && <div data-v="ap.one.runway"><RunwayView {...chart} pick={{ value: picked, press: 'ap.runway', onPick: pick, onOpen: open, open: { text: words.openFlight, press: 'ap.landing' } }} /></div>}
      {note && <p className="wl-page-insights__sub" data-v="ap.one.beside">{note}</p>}
    </section>
  );
}

function Winds({ sub, chart, open, elsewhere }: NonNullable<AirportPage['rose']> & Open & { elsewhere?: string }) {
  const [picked, pick] = useKept('ap.wind', '');
  return (
    <section className="wl-page-logbook__all wl-page-insights__section" aria-labelledby="winds">
      <h2 className="wl-page-logbook__title" id="winds">{words.rose}</h2>
      <p className="wl-page-insights__sub">{sub}</p>
      <div data-v="ap.one.winds"><WindRose {...chart} pick={{ value: picked, press: 'ap.wind', onPick: pick, onOpen: open, elsewhere, open: { text: words.openFlight, press: 'ap.landing' } }} /></div>
    </section>
  );
}

function Landings({ rows, open }: { rows: NonNullable<AirportPage['landings']> } & Open) {
  const [all, setAll] = useKept('ap.landings', false), list = useRef<HTMLDivElement>(null);
  return (
    <section className="wl-page-logbook__all wl-page-insights__section" aria-labelledby="landings">
      <h2 className="wl-page-logbook__title" id="landings">{words.landings}</h2>
      <div data-v="ap.one.landings" ref={list} tabIndex={-1}><FigureTable label={words.landings} {...tables.landings} rows={all ? rows : rows.slice(0, FEW.landings)} opens={{ press: 'ap.landing', onOpen: open }} /></div>
      {!all && rows.length > FEW.landings && <All press="ap.landings.all" list={list} onAll={() => setAll(true)} />}
    </section>
  );
}

export default function OneAirport({ view, code, onSub, down }: TabProps) {
  const infoOf = useInfo(), airport = useMemo(() => airportOf(view, code, infoOf), [view, code, infoOf]), title = useRef<HTMLHeadingElement>(null), [drawn, setDrawn] = useState(false), [above, setAbove] = useState<string | null>(null);
  // What is drawn by its width knows it only now, and is drawn again: a phone's list in place of the table. The way back from a flight waits for it.
  useLayoutEffect(() => setDrawn(true), []);
  useReading(!drawn);
  const opens = (flight: string) => down({ tab: 'logbook', flight });
  // The arrow that was pressed is gone, and the focus with it, or the page has put it on the tab: it goes on at the airport, which is read out then.
  useLayoutEffect(() => { const at = document.activeElement ?? document.body; if (at === document.body || at.matches('[role="tab"]')) title.current?.focus(); }, [code]);
  if (!airport) return null;
  const { figures, runway, rose, landings, taxi } = airport, city = `#${skylineOf(airport.code)}`;
  return (
    <div className="wl-page-logbook">
      <section className="wl-page-logbook__all wl-page-insights__section" aria-labelledby="one-airport">
        <div className="wl-page-insights__head"><div><Button kind="link" icon="chevron-left" press="ap.back" onPress={() => { placeOf(view).back = airport.code; onSub({ tab: 'airports' }); }}>{words.back}</Button></div>{figures.length > 0 && <Measured {...airport.how} />}</div>
        <div className="wl-page-insights-airports__place" data-v="ap.one">
          <svg className="wl-page-insights-airports__city" viewBox="0 0 400 120" aria-hidden="true" focusable="false"><use href={city} xlinkHref={city} width="400" height="120" /></svg>
          {airport.name && <p className="wl-page-insights__sub">{airport.name}</p>}
          <h2 className="wl-page-insights-airports__title" id="one-airport" tabIndex={-1} ref={title}><Ways text={airport.title} ways={airport.ways} /></h2>
          <p className="wl-page-insights-airports__say">{airport.visits}</p>
          {airport.filed && <p className="wl-page-insights__sub">{airport.filed}</p>}
        </div>
        {figures.length > 0 && (
          <ul className="wl-page-insights-airports__values">
            {figures.map(({ id, note, sign, ways, noteWays, ...f }) => <li data-wide={id === 'runways' || undefined} key={id}><Value wire={id === 'g' ? 'ins.g' : 'ap.one.figures'} {...f} {...drawnWays(f.figure, ways)} state={sign ? 'sign' : 'ok'} sign={sign} />{note && <Note><Ways text={note} ways={noteWays} /></Note>}</li>)}
          </ul>
        )}
      </section>
      {runway && <Safe part="airport.runway" on={airport} key={airport.code}><Runway {...runway} open={opens} onChosen={setAbove} /></Safe>}
      {rose && <Safe part="airport.winds" on={airport} key={`${airport.code} winds`}><Winds {...rose} open={opens} elsewhere={above ?? undefined} /></Safe>}
      {landings && <Safe part="airport.landings" on={airport}><Landings rows={landings} open={opens} /></Safe>}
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
const Note = ({ children }: { children: ReactNode }) => <p className="wl-page-insights-airports__under">{children}</p>;
