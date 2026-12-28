// Airports: where the pilot has landed, as rows with a globe beside them, the newest places, and the routes. A press on a row turns the globe to
// its airport and says it; only the arrow at its end opens the airport. What the globe shows stands in the rows too.
import { useLayoutEffect, useMemo, useRef, useState, type ReactNode, type RefObject } from 'react';
import { airportsOf, FEW, shownOf, tables, words, type AirportsTab } from '../../stage/insights/airports.ts';
import { leftOut, words as log } from '../../stage/logbook.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Icon } from '../../ui/base/Icon.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { FigureTable } from '../../ui/data/FigureTable.tsx';
import { Globe } from '../../ui/data/Globe.tsx';
import { Stamps } from '../../ui/data/Stamps.tsx';
import { skylineOf } from '../../ui/lib/skyline.ts';
import { Safe } from '../Safe.tsx';
import { Measured } from './Measured.tsx';
import { placeOf, type Place } from './airportPlace.ts';
import type { TabProps } from './tab.ts';
import { useInfo } from './useNames.ts';
import { Ways, withWays } from './Ways.tsx';

type Open = (code: string) => void;
/** The button goes with its press: the focus stays with the list. */
export const All = ({ press, list, onAll }: { press: string; list: RefObject<HTMLElement | null>; onAll: () => void }) => <div><Button kind="quiet" press={press} onPress={() => { list.current?.focus(); onAll(); }}>{words.all}</Button></div>;
const Under = ({ children }: { children: ReactNode }) => (children ? <span className="wl-page-insights-airports__under">{children}</span> : null);

function List({ airports: { rows, none }, place, chosen, onChoose, onOpen }: Pick<AirportsTab, 'airports'> & { place: Place; chosen: string; onChoose: Open; onOpen: Open }) {
  const [all, setAll] = useState(place.airports), list = useRef<HTMLUListElement>(null);
  // Back from an airport: its button is gone and the focus with it, so it goes on at the arrow. Only after Back: a press on a tab keeps the focus there.
  useLayoutEffect(() => {
    const { back } = place;
    if (place.stamp) return;
    place.back = null;
    if (back !== null) [...list.current?.querySelectorAll<HTMLElement>('[data-code]') ?? []].find((e) => e.dataset.code === back)?.focus();
  }, [place]);
  return (
    <>
      {none && <p className="wl-page-logbook__quiet">{none}</p>}
      <ul data-v="ap.list" aria-label={words.list} ref={list} tabIndex={-1}>
        {shownOf(rows, chosen, all).map((a) => (
          <li className="wl-page-insights-airports__row" key={a.code}>
            <button type="button" className="wl-page-insights-airports__pick" aria-pressed={a.code === chosen} data-press="ap.pick" onClick={() => onChoose(a.code)}>
              <span><b className="wl-page-insights-airports__code">{a.code}</b> <Under>{a.name}</Under></span>
              <span className="wl-page-insights-airports__cell" data-alone={!a.landing || undefined}>{a.visits} <Under>{a.flights}</Under></span>
              {a.landing && <span className="wl-page-insights-airports__cell" data-v={a.landing.by === 'g' ? 'ins.g' : undefined}><span className={a.landing.by ? 'wl-page-insights-airports__figure' : 'wl-page-logbook__quiet'}>{a.landing.figure}</span> <Under>{a.landing.under}</Under></span>}
              {a.filed && <span className="wl-page-insights-airports__under wl-page-insights-airports__filed">{a.filed}</span>}
            </button>
            <button type="button" className="wl-page-insights-airports__open" aria-label={a.opens} data-press="ap.open" data-code={a.code} onClick={() => onOpen(a.code)}><Icon name="chevron-right" size={18} /></button>
          </li>
        ))}
      </ul>
      {!all && rows.length > FEW.airports && <All press="ap.all" list={list} onAll={() => { place.airports = true; setAll(true); }} />}
    </>
  );
}

function Newest({ sub, rows, place, onOpen }: NonNullable<AirportsTab['places']> & { place: Place; onOpen: Open }) {
  const list = useRef<HTMLDivElement>(null);
  // Back from one that a stamp has opened: the list may not have it yet.
  useLayoutEffect(() => {
    if (!place.stamp) return;
    list.current?.querySelectorAll('button')[rows.findIndex((r) => r.code === place.back)]?.focus();
    place.stamp = false;
    place.back = null;
  }, [place]);
  return (
    <section className="wl-page-logbook__all wl-page-insights__section" aria-labelledby="newest">
      <div className="wl-page-insights__head">
        <h2 className="wl-page-logbook__title" id="newest">{words.newest}</h2>
        {sub && <p className="wl-page-insights__sub">{sub}</p>}
      </div>
      <div data-v="ap.newest" ref={list}><Stamps stamps={rows.map((s) => ({ ...s, drawing: skylineOf(s.code).replace('sky-', '') }))} empty={words.noPlace} press="ap.open" onOpen={onOpen} /></div>
    </section>
  );
}

function Routes({ rows, sub, how, place }: NonNullable<AirportsTab['routes']> & { place: Place }) {
  const [all, setAll] = useState(place.routes), list = useRef<HTMLDivElement>(null);
  return (
    <section className="wl-page-logbook__all wl-page-insights__section" aria-labelledby="routes">
      <div className="wl-page-insights__head">
        <h2 className="wl-page-logbook__title" id="routes">{words.routes}</h2>
        <Measured {...how} />
        {rows.length > 0 && <p className="wl-page-insights__sub">{sub}</p>}
      </div>
      <div data-v="ap.routes" ref={list} tabIndex={-1}>
        {rows.length ? <FigureTable label={words.routes} {...tables.routes} rows={withWays(all ? rows : rows.slice(0, FEW.routes))} /> : <p className="wl-page-logbook__quiet">{words.noRoute}</p>}
      </div>
      {!all && rows.length > FEW.routes && <All press="ap.routes.all" list={list} onAll={() => { place.routes = true; setAll(true); }} />}
    </section>
  );
}

export default function Airports({ view, start, onSub, still }: TabProps) {
  const infoOf = useInfo(), tab = useMemo(() => airportsOf(view, infoOf), [view, infoOf]), place = placeOf(view), [picked, setPicked] = useState(place.picked), [asked, setAsked] = useState(0), globe = useRef<HTMLElement>(null);
  const pick = (code: string) => { place.picked = code; setPicked(code); };
  // Beside a long list, and under it on a phone, the globe may be out of sight.
  const show = (code: string) => { pick(code); setAsked(asked + 1); globe.current?.scrollIntoView?.({ block: 'nearest', behavior: still ? 'auto' : 'smooth' }); };
  const open = (code: string) => onSub({ tab: 'airport', key: code });
  const left = leftOut(view), unread = left && <p data-v="log.left">{left}</p>, begin = !view.flights && <div data-v="log.empty"><Button press="log.start" onPress={start}>{log.none}</Button></div>;
  if (!tab) return <>{unread}<div className="wl-page-logbook__group"><Sentence>{log.first}</Sentence>{begin}</div></>;
  const { top, map, airports, places, routes } = tab, there = airports.rows.find((a) => a.code === picked) ?? airports.rows.find((a) => a.code === tab.first);
  return (
    <>
      {unread}
      <div className="wl-page-logbook">
        <section className="wl-page-logbook__wide wl-page-insights__section" aria-labelledby="airports">
          <div data-v="ap.top">
            <div className="wl-page-insights__head"><h2 className="wl-page-insights-airports__title" id="airports">{top.title}</h2><Measured {...airports.how} /></div>
            {top.say && <p className="wl-page-insights-airports__say"><Ways text={top.say} ways={top.ways} /></p>}
            {top.note && <p className="wl-page-insights__sub">{top.note}</p>}
          </div>
          <List airports={airports} place={place} chosen={there?.code ?? ''} onChoose={show} onOpen={open} />
        </section>
        {there && (
          <section className="wl-page-logbook__narrow wl-page-insights__section" aria-label={map.title} ref={globe}>
            <div data-v="ap.map"><Safe part="logbook.globe" on={tab}><Globe {...map.globe} value={there.code} said={there.said} asked={asked} onChoose={pick} /></Safe></div>
            <div className="wl-page-insights__head"><span /><Measured {...map.how} />{map.sub && <p className="wl-page-insights__sub">{map.sub}</p>}</div>
            {map.note && <p className="wl-page-insights__sub">{map.note}</p>}
          </section>
        )}
        {places && <Safe part="logbook.newest" on={tab}><Newest {...places} place={place} onOpen={(code) => { place.stamp = true; open(code); }} /></Safe>}
        {routes && <Safe part="logbook.routes" on={tab}><Routes {...routes} place={place} /></Safe>}
      </div>
      {begin}
    </>
  );
}
