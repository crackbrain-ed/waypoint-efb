// Airports: a globe with where the pilot has flown, the airports as rows beside it, and the routes. A press on a row turns the globe to its
// airport and says it; only the arrow at its end opens the airport. What the globe shows stands in the rows too.
import { useLayoutEffect, useMemo, useRef, useState, type ReactNode, type RefObject } from 'react';
import { airportsOf, FEW, shownOf, words, type AirportsTab } from '../../stage/insights/airports.ts';
import { leftOut, words as log } from '../../stage/logbook.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Icon } from '../../ui/base/Icon.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { Globe } from '../../ui/data/Globe.tsx';
import { Measured } from './Measured.tsx';
import type { Insights } from '../../state.ts';
import type { TabProps } from './tab.ts';
import { useInfo } from './useNames.ts';

/** Where the pilot was in the lists, while an airport is open: Back comes to the same place. It goes with the flights it was made for. */
interface Place { picked: string | null; airports: boolean; routes: boolean; opened: string | null }
const places = new WeakMap<Insights, Place>();
function placeOf(view: Insights): Place {
  let place = places.get(view);
  if (!place) places.set(view, place = { picked: null, airports: false, routes: false, opened: null });
  return place;
}

function Head({ id, title, how, sub }: { id: string; title: string; how: AirportsTab['map']['how']; sub?: string | null }) {
  return (
    <div className="wl-page-insights__head">
      <h2 className="wl-page-logbook__title" id={id}>{title}</h2>
      <Measured {...how} />
      {sub && <p className="wl-page-insights__sub">{sub}</p>}
    </div>
  );
}
/** The button goes with its press: the focus stays with the list. */
const All = ({ press, list, onAll }: { press: string; list: RefObject<HTMLUListElement | null>; onAll: () => void }) => <div><Button kind="link" press={press} onPress={() => { list.current?.focus(); onAll(); }}>{words.all}</Button></div>;
const Under = ({ children }: { children: ReactNode }) => (children ? <span className="wl-page-insights-airports__under">{children}</span> : null);

function List({ airports: { rows, none, how }, place, chosen, onChoose, onOpen }: Pick<AirportsTab, 'airports'> & { place: Place; chosen: string; onChoose: (code: string) => void; onOpen: (code: string) => void }) {
  const [all, setAll] = useState(place.airports), list = useRef<HTMLUListElement>(null);
  // Back from an airport: the focus goes on at its arrow.
  useLayoutEffect(() => {
    const { opened } = place, at = document.activeElement ?? document.body;
    place.opened = null;
    if (opened !== null && (at === document.body || at.matches('[role="tab"]'))) [...list.current?.querySelectorAll<HTMLElement>('[data-code]') ?? []].find((e) => e.dataset.code === opened)?.focus();
  }, [place]);
  return (
    <section className="wl-page-insights__section" aria-labelledby="airport-list">
      <Head id="airport-list" title={words.list} how={how} />
      {none && <p className="wl-page-logbook__quiet">{none}</p>}
      <ul data-v="ap.list" ref={list} tabIndex={-1}>
        {shownOf(rows, chosen, all).map((a) => (
          <li className="wl-page-insights-airports__row" key={a.code}>
            <button type="button" className="wl-page-insights-airports__pick" aria-pressed={a.code === chosen} data-press="ap.pick" onClick={() => onChoose(a.code)}>
              <span><b className="wl-page-insights-airports__code">{a.code}</b> <Under>{a.name}</Under></span>
              <span className="wl-page-insights-airports__cell" data-alone={!a.landing || undefined}>{a.visits} <Under>{a.flights}</Under></span>
              {a.landing && <span className="wl-page-insights-airports__cell" data-v={a.landing.by === 'g' ? 'ins.g' : undefined}><span className={a.landing.by ? 'wl-page-insights-airports__figure' : 'wl-page-logbook__quiet'}>{a.landing.figure}</span> <Under>{a.landing.under}</Under></span>}
              {a.filed && <span className="wl-page-insights-airports__under wl-page-insights-airports__filed">{a.filed}</span>}
            </button>
            <button type="button" className="wl-page-insights-airports__open" aria-label={a.opens} data-press="ap.open" data-code={a.code} onClick={() => { place.opened = a.code; onOpen(a.code); }}><Icon name="chevron-right" size={18} /></button>
          </li>
        ))}
      </ul>
      {!all && rows.length > FEW.airports && <All press="ap.all" list={list} onAll={() => { place.airports = true; setAll(true); }} />}
    </section>
  );
}

function Routes({ rows, sub, how, place }: NonNullable<AirportsTab['routes']> & { place: Place }) {
  const [all, setAll] = useState(place.routes), list = useRef<HTMLUListElement>(null);
  return (
    <section className="wl-page-insights__section" aria-labelledby="routes">
      <Head id="routes" title={words.routes} how={how} sub={rows.length ? sub : null} />
      <div data-v="ap.routes">
        {rows.length === 0 && <p className="wl-page-logbook__quiet">{words.noRoute}</p>}
        <ul ref={list} tabIndex={-1}>
          {(all ? rows : rows.slice(0, FEW.routes)).map((r) => (
            <li className="wl-page-insights-airports__route" key={r.id}>
              <b className="wl-page-insights-airports__code">{r.route}</b>
              <span className="wl-page-insights-airports__cell">{r.flights}</span>
              <span className="wl-page-insights-airports__cell"><span className={r.recorded ? 'wl-page-insights-airports__figure' : 'wl-page-logbook__quiet'}>{r.block}</span> {r.under.map((text) => <Under key={text}>{text}</Under>)}</span>
              {r.names && <span className="wl-page-insights-airports__under wl-page-insights-airports__names">{r.names}</span>}
            </li>
          ))}
        </ul>
      </div>
      {!all && rows.length > FEW.routes && <All press="ap.routes.all" list={list} onAll={() => { place.routes = true; setAll(true); }} />}
    </section>
  );
}

export default function Airports({ view, start, onSub, still }: TabProps) {
  const infoOf = useInfo(), tab = useMemo(() => airportsOf(view, infoOf), [view, infoOf]), place = placeOf(view), [picked, setPicked] = useState(place.picked), [asked, setAsked] = useState(0), globe = useRef<HTMLElement>(null);
  const pick = (code: string) => { place.picked = code; setPicked(code); };
  // Beside a long list, and over it on a phone, the globe may be out of sight.
  const show = (code: string) => { pick(code); setAsked(asked + 1); globe.current?.scrollIntoView?.({ block: 'nearest', behavior: still ? 'auto' : 'smooth' }); };
  const left = leftOut(view), unread = left && <p data-v="log.left">{left}</p>, begin = !view.flights && <div data-v="log.empty"><Button press="log.start" onPress={start}>{log.none}</Button></div>;
  if (!tab) return <>{unread}<div className="wl-page-logbook__group"><Sentence>{log.first}</Sentence>{begin}</div></>;
  const { top, map, airports, routes } = tab, there = airports.rows.find((a) => a.code === picked) ?? airports.rows.find((a) => a.code === tab.first);
  return (
    <>
      {unread}
      <div className="wl-page-logbook">
        <section className="wl-page-logbook__all" aria-labelledby="airports" data-v="ap.top">
          <h2 className="wl-page-insights-airports__title" id="airports">{top.title}</h2>
          {top.say && <p className="wl-page-insights-airports__say">{top.say}</p>}
          {top.note && <p className="wl-page-insights__sub">{top.note}</p>}
        </section>
        {there && (
          <section className="wl-page-logbook__wide wl-page-insights__section" aria-labelledby="map" ref={globe}>
            <Head id="map" title={map.title} how={map.how} sub={map.sub} />
            <div data-v="ap.map"><Globe {...map.globe} value={there.code} said={there.said} asked={asked} onChoose={pick} /></div>
            {map.note && <p className="wl-page-insights__sub">{map.note}</p>}
          </section>
        )}
        <div className="wl-page-logbook__narrow wl-page-insights-airports__beside">
          <List airports={airports} place={place} chosen={there?.code ?? ''} onChoose={show} onOpen={(code) => onSub({ tab: 'airport', key: code })} />
          {routes && <Routes {...routes} place={place} />}
        </div>
      </div>
      {begin}
    </>
  );
}
