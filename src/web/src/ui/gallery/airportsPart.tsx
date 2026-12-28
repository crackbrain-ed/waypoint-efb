import { useState, type ReactNode } from 'react';
import { Button } from '../base/Button.tsx';
import { Icon } from '../base/Icon.tsx';
import { Sentence } from '../base/Sentence.tsx';
import { Value } from '../base/Value.tsx';
import { Bars, type BarsProps } from '../data/Bars.tsx';
import { FigureTable, type FigureRow } from '../data/FigureTable.tsx';
import { Globe, type GlobeProps } from '../data/Globe.tsx';
import { chosenOn, RunwayView, type RunwayViewProps } from '../data/RunwayView.tsx';
import { WindRose, type WindRoseProps } from '../weather/WindRose.tsx';
import { Stamps, type Stamp } from '../data/Stamps.tsx';
import { drawnNumbers, How, nothing, Numbers, withNumbers, type Way, type HowFacts, type HowWords } from './bookParts.tsx';

/** The tab Airports and one airport, from data that was worked out once. pages/logbook/airportsScene.test.ts holds them to the page. */
interface AirportRow { code: string; name: string | null; visits: string; flights: string | null; filed: string | null; landing: { by: 'g' | 'rate' | null; figure: string; under: string } | null; opens: string; said: string }
type Table = { head: string[]; least: number };
export interface AirportsWords {
  words: Record<'list' | 'newest' | 'noPlace' | 'routes' | 'all' | 'back' | 'taxi' | 'noRoute' | 'fewTaxi' | 'runway' | 'rose' | 'openFlight' | 'landings', string>; few: { airports: number; routes: number; landings: number }; tables: { routes: Table; landings: Table };
  start: string; first: string; how: HowWords;
}
export interface AirportsData {
  /** Null without any flight. */
  tab: null | {
    top: { title: string; say: string | null; ways?: Way[]; note: string | null };
    map: { title: string; globe: Omit<GlobeProps, 'value' | 'said' | 'asked' | 'onChoose'>; sub: string | null; note: string | null; how: HowFacts };
    first: string;
    airports: { rows: AirportRow[]; none: string | null; how: HowFacts };
    /** With the drawing of each city. */
    places: { sub: string | null; rows: Stamp[] } | null;
    routes: { rows: FigureRow[]; sub: string; how: HowFacts } | null;
  };
  begin: boolean;
}
export interface OneAirportData {
  one: {
    code: string; title: string; ways: Way[]; name: string | null; visits: string; filed: string | null; how: HowFacts;
    figures: { id: string; label: string; figure?: string; ways?: Way[]; noteWays?: Way[]; unit?: string; sign?: string; note?: string }[];
    runway: { sub: string | null; chart: Omit<RunwayViewProps, 'pick'> | null; note: string | null; how: HowFacts } | null;
    rose: { sub: string; chart: Omit<WindRoseProps, 'pick'> } | null;
    landings: FigureRow[] | null;
    taxi: { sub: string | null; how: HowFacts; ways: { title: string; chart: BarsProps | null; none: string }[] | null };
  };
  /** The drawing of its city. */
  city: string;
}

const Under = ({ children }: { children: ReactNode }) => (children ? <span className="wl-page-insights-airports__under">{children}</span> : null);
const All = ({ press, text }: { press: string; text: string }) => <div><Button kind="quiet" press={press} onPress={nothing}>{text}</Button></div>;
const Head = ({ id, title, told, how, sub }: { id: string; title: string; told?: HowFacts; how: HowWords; sub?: string | null }) => <div className="wl-page-insights__head"><h2 className="wl-page-logbook__title" id={id}>{title}</h2>{told && <How {...told} said={how} />}{sub && <p className="wl-page-insights__sub">{sub}</p>}</div>;
const Part = ({ id, children }: { id: string; children: ReactNode }) => <section className="wl-page-logbook__all wl-page-insights__section" aria-labelledby={id}>{children}</section>;

export function AirportsPart({ tab, begin, words, few, tables, start, first, how }: AirportsData & AirportsWords) {
  const [value, setValue] = useState(tab?.first ?? ''), [asked, setAsked] = useState(0);
  const button = begin && <div data-v="log.empty"><Button press="log.start" onPress={nothing}>{start}</Button></div>;
  if (!tab) return <div className="wl-page-logbook__group"><Sentence>{first}</Sentence>{button}</div>;
  const { top, map, airports: { rows, none, how: howList }, places, routes } = tab, there = rows.find((a) => a.code === value), firsts = rows.slice(0, few.airports);
  return (
    <>
      <div className="wl-page-logbook">
        <section className="wl-page-logbook__wide wl-page-insights__section" aria-labelledby="airports">
          <div data-v="ap.top">
            <div className="wl-page-insights__head"><h2 className="wl-page-insights-airports__title" id="airports">{top.title}</h2><How {...howList} said={how} /></div>
            {top.say && <p className="wl-page-insights-airports__say"><Numbers text={top.say} ways={top.ways} /></p>}
            {top.note && <p className="wl-page-insights__sub">{top.note}</p>}
          </div>
          {none && <p className="wl-page-logbook__quiet">{none}</p>}
          <ul data-v="ap.list" aria-label={words.list} tabIndex={-1}>
            {[...firsts, ...(there && !firsts.includes(there) ? [there] : [])].map((a) => (
              <li className="wl-page-insights-airports__row" key={a.code}>
                <button type="button" className="wl-page-insights-airports__pick" aria-pressed={a.code === value} data-press="ap.pick" onClick={() => { setValue(a.code); setAsked(asked + 1); }}>
                  <span><b className="wl-page-insights-airports__code">{a.code}</b> <Under>{a.name}</Under></span>
                  <span className="wl-page-insights-airports__cell" data-alone={!a.landing || undefined}>{a.visits} <Under>{a.flights}</Under></span>
                  {a.landing && <span className="wl-page-insights-airports__cell" data-v={a.landing.by === 'g' ? 'ins.g' : undefined}><span className={a.landing.by ? 'wl-page-insights-airports__figure' : 'wl-page-logbook__quiet'}>{a.landing.figure}</span> <Under>{a.landing.under}</Under></span>}
                  {a.filed && <span className="wl-page-insights-airports__under wl-page-insights-airports__filed">{a.filed}</span>}
                </button>
                <button type="button" className="wl-page-insights-airports__open" aria-label={a.opens} data-press="ap.open" data-code={a.code} onClick={nothing}><Icon name="chevron-right" size={18} /></button>
              </li>
            ))}
          </ul>
          {rows.length > few.airports && <All press="ap.all" text={words.all} />}
        </section>
        {there && (
          <section className="wl-page-logbook__narrow wl-page-insights__section" aria-label={map.title}>
            <div data-v="ap.map"><Globe {...map.globe} value={value} said={there.said} asked={asked} onChoose={setValue} /></div>
            <div className="wl-page-insights__head"><span /><How {...map.how} said={how} />{map.sub && <p className="wl-page-insights__sub">{map.sub}</p>}</div>
            {map.note && <p className="wl-page-insights__sub">{map.note}</p>}
          </section>
        )}
        {places && <Part id="newest"><Head id="newest" title={words.newest} how={how} sub={places.sub} /><div data-v="ap.newest"><Stamps stamps={places.rows} empty={words.noPlace} press="ap.open" onOpen={nothing} /></div></Part>}
        {routes && (
          <Part id="routes">
            <Head id="routes" title={words.routes} told={routes.how} how={how} sub={routes.rows.length ? routes.sub : null} />
            <div data-v="ap.routes" tabIndex={-1}>{routes.rows.length ? <FigureTable label={words.routes} {...tables.routes} rows={withNumbers(routes.rows.slice(0, few.routes))} /> : <p className="wl-page-logbook__quiet">{words.noRoute}</p>}</div>
            {routes.rows.length > few.routes && <All press="ap.routes.all" text={words.all} />}
          </Part>
        )}
      </div>
      {button}
    </>
  );
}

export function OneAirportPart({ one: { title, ways, name, visits, filed, figures, runway, rose, landings, taxi, how: told }, city, words, few, tables, how }: OneAirportData & AirportsWords) {
  const [picked, pick] = useState(''), [blown, blow] = useState('');
  return (
    <div className="wl-page-logbook">
      <Part id="one-airport">
        <div className="wl-page-insights__head"><div><Button kind="link" icon="chevron-left" press="ap.back" onPress={nothing}>{words.back}</Button></div>{figures.length > 0 && <How {...told} said={how} />}</div>
        <div className="wl-page-insights-airports__place" data-v="ap.one">
          <svg className="wl-page-insights-airports__city" viewBox="0 0 400 120" aria-hidden="true" focusable="false"><use href={`#${city}`} xlinkHref={`#${city}`} width="400" height="120" /></svg>
          {name && <p className="wl-page-insights__sub">{name}</p>}
          <h2 className="wl-page-insights-airports__title" id="one-airport" tabIndex={-1}><Numbers text={title} ways={ways} /></h2>
          <p className="wl-page-insights-airports__say">{visits}</p>
          {filed && <p className="wl-page-insights__sub">{filed}</p>}
        </div>
        {figures.length > 0 && (
          <ul className="wl-page-insights-airports__values">
            {figures.map(({ id, note, sign, ways, noteWays, ...f }) => <li data-wide={id === 'runways' || undefined} key={id}><Value wire={id === 'g' ? 'ins.g' : 'ap.one.figures'} {...f} {...drawnNumbers(f.figure, ways)} state={sign ? 'sign' : 'ok'} sign={sign} />{note && <p className="wl-page-insights-airports__under"><Numbers text={note} ways={noteWays} /></p>}</li>)}
          </ul>
        )}
      </Part>
      {runway && (
        <Part id="on-runway">
          <Head id="on-runway" title={words.runway} told={runway.how} how={how} sub={runway.sub} />
          {runway.chart && <div data-v="ap.one.runway"><RunwayView {...runway.chart} pick={{ value: picked, press: 'ap.runway', onPick: pick, onOpen: nothing, open: { text: words.openFlight, press: 'ap.landing' } }} /></div>}
          {runway.note && <p className="wl-page-insights__sub" data-v="ap.one.beside">{runway.note}</p>}
        </Part>
      )}
      {rose && (
        <Part id="winds">
          <h2 className="wl-page-logbook__title" id="winds">{words.rose}</h2>
          <p className="wl-page-insights__sub">{rose.sub}</p>
          <div data-v="ap.one.winds"><WindRose {...rose.chart} pick={{ value: blown, press: 'ap.wind', onPick: blow, onOpen: nothing, elsewhere: (runway?.chart && chosenOn(runway.chart.landings, picked)) ?? undefined, open: { text: words.openFlight, press: 'ap.landing' } }} /></div>
        </Part>
      )}
      {landings && (
        <Part id="landings">
          <h2 className="wl-page-logbook__title" id="landings">{words.landings}</h2>
          <div data-v="ap.one.landings" tabIndex={-1}><FigureTable label={words.landings} {...tables.landings} rows={landings.slice(0, few.landings)} opens={{ press: 'ap.landing', onOpen: nothing }} /></div>
          {landings.length > few.landings && <All press="ap.landings.all" text={words.all} />}
        </Part>
      )}
      <Part id="taxi">
        <Head id="taxi" title={words.taxi} told={taxi.how} how={how} sub={taxi.sub} />
        <div data-v="ap.one.taxi">
          {taxi.ways ? (
            <div className="wl-page-insights-airports__ways">
              {taxi.ways.map(({ title, chart, none }) => <div key={title}><h3 className="wl-page-insights-airports__way">{title}</h3>{chart ? <Bars {...chart} /> : <p className="wl-page-insights__empty">{none}</p>}</div>)}
            </div>
          ) : <p className="wl-page-logbook__quiet">{words.fewTaxi}</p>}
        </div>
      </Part>
    </div>
  );
}
