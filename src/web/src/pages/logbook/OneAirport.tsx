// One airport, one press from Airports: its city, how often the pilot landed there, how those landings went, where on the runway, each of them,
// and the taxi times.
import { useLayoutEffect, useMemo, useRef, useState } from 'react';
import { airportOf, FEW, tables, words, type AirportPage } from '../../stage/insights/airports.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Value } from '../../ui/base/Value.tsx';
import { Bars } from '../../ui/data/Bars.tsx';
import { FigureTable } from '../../ui/data/FigureTable.tsx';
import { RunwayView } from '../../ui/data/RunwayView.tsx';
import { skylineOf } from '../../ui/lib/skyline.ts';
import { All } from './Airports.tsx';
import { placeOf } from './airportPlace.ts';
import { Measured } from './Measured.tsx';
import type { TabProps } from './tab.ts';
import { useKept } from './useKept.ts';
import { useInfo } from './useNames.ts';

type Open = Pick<TabProps, 'open'>;
function Runway({ sub, chart, note, how, open }: NonNullable<AirportPage['runway']> & Open) {
  // The drawing chooses the newest first.
  const [picked, pick] = useKept('ap.runway', '');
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

const LANDING = '[data-press="ap.landing"]';
/** Back from a flight: the page stands where it was left, with the focus on the press that opened it. */
function useLeft(open: TabProps['open']) {
  const page = useRef<HTMLDivElement>(null), [left, leave] = useKept<{ scroll: number; nth: number } | null>('ap.left', null), [drawn, setDrawn] = useState(false);
  const mainOf = () => page.current!.closest('main'), presses = () => [...page.current!.querySelectorAll<HTMLElement>(LANDING)];
  // What is drawn by its width knows it only now, and is drawn again with this: a phone's list in place of the table.
  useLayoutEffect(() => setDrawn(true), []);
  useLayoutEffect(() => {
    if (!drawn || !left || !page.current) return;
    leave(null);
    presses()[left.nth]?.focus({ preventScroll: true });
    const main = mainOf();
    if (main) main.scrollTop = left.scroll;
  }, [drawn]);
  return { page, opens: (id: string) => { leave({ scroll: mainOf()?.scrollTop ?? 0, nth: presses().findIndex((e) => e === document.activeElement) }); open(id); } };
}

export default function OneAirport({ view, code, onSub, open }: TabProps) {
  const infoOf = useInfo(), airport = useMemo(() => airportOf(view, code, infoOf), [view, code, infoOf]), title = useRef<HTMLHeadingElement>(null), { page, opens } = useLeft(open);
  // The arrow that was pressed is gone, and the focus with it, or the page has put it on the tab: it goes on at the airport, which is read out then.
  useLayoutEffect(() => { const at = document.activeElement ?? document.body; if (at === document.body || at.matches('[role="tab"]')) title.current?.focus(); }, [code]);
  if (!airport) return null;
  const { figures, runway, landings, taxi } = airport, city = `#${skylineOf(airport.code)}`;
  return (
    <div className="wl-page-logbook" ref={page}>
      <section className="wl-page-logbook__all wl-page-insights__section" aria-labelledby="one-airport">
        <div className="wl-page-insights__head"><div><Button kind="link" icon="chevron-left" press="ap.back" onPress={() => { placeOf(view).back = airport.code; onSub({ tab: 'airports' }); }}>{words.back}</Button></div>{figures.length > 0 && <Measured {...airport.how} />}</div>
        <div className="wl-page-insights-airports__place" data-v="ap.one">
          <svg className="wl-page-insights-airports__city" viewBox="0 0 400 120" aria-hidden="true" focusable="false"><use href={city} xlinkHref={city} width="400" height="120" /></svg>
          {airport.name && <p className="wl-page-insights__sub">{airport.name}</p>}
          <h2 className="wl-page-insights-airports__title" id="one-airport" tabIndex={-1} ref={title}>{airport.title}</h2>
          <p className="wl-page-insights-airports__say">{airport.visits}</p>
          {airport.filed && <p className="wl-page-insights__sub">{airport.filed}</p>}
        </div>
        {figures.length > 0 && (
          <ul className="wl-page-insights-airports__values">
            {figures.map(({ id, note, sign, ...f }) => <li data-wide={id === 'runways' || undefined} key={id}><Value wire={id === 'g' ? 'ins.g' : 'ap.one.figures'} {...f} state={sign ? 'sign' : 'ok'} sign={sign} />{note && <Note>{note}</Note>}</li>)}
          </ul>
        )}
      </section>
      {runway && <Runway {...runway} open={opens} key={airport.code} />}
      {landings && <Landings rows={landings} open={opens} />}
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
