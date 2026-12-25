import { useState, type ReactNode } from 'react';
import { Button } from '../base/Button.tsx';
import { Icon } from '../base/Icon.tsx';
import { Sentence } from '../base/Sentence.tsx';
import { Value } from '../base/Value.tsx';
import { Bars, type BarsProps } from '../data/Bars.tsx';
import { Globe, type GlobeProps } from '../data/Globe.tsx';
import { How, nothing, type HowFacts, type HowWords } from './bookParts.tsx';

/** The tab Airports and one airport, from data that was worked out once. pages/logbook/airportsScene.test.ts holds them to the page. */
interface AirportRow { code: string; name: string | null; visits: string; flights: string | null; filed: string | null; landing: { by: 'g' | 'rate' | null; figure: string; under: string } | null; opens: string; said: string }
interface RouteRow { id: string; route: string; names: string | null; flights: string; block: string; recorded: boolean; under: string[] }
export interface AirportsWords { words: Record<'list' | 'routes' | 'all' | 'back' | 'taxi' | 'noRoute' | 'fewTaxi', string>; few: { airports: number; routes: number }; start: string; first: string; how: HowWords }
export interface AirportsData {
  /** Null without any flight. */
  tab: null | {
    top: { title: string; say: string | null; note: string | null };
    map: { title: string; globe: Omit<GlobeProps, 'value' | 'said' | 'asked' | 'onChoose'>; sub: string | null; note: string | null; how: HowFacts };
    first: string;
    airports: { rows: AirportRow[]; none: string | null; how: HowFacts };
    routes: { rows: RouteRow[]; sub: string; how: HowFacts } | null;
  };
  begin: boolean;
}
export interface OneAirportData {
  one: {
    code: string; name: string | null; visits: string; filed: string | null; how: HowFacts;
    figures: { id: string; label: string; figure?: string; unit?: string; sign?: string; note?: string }[];
    taxi: { sub: string | null; how: HowFacts; ways: { title: string; chart: BarsProps | null; none: string }[] | null };
  };
  /** The drawing of its city. */
  city: string;
}

const Under = ({ children }: { children: ReactNode }) => (children ? <span className="wl-page-insights-airports__under">{children}</span> : null);
const All = ({ press, text }: { press: string; text: string }) => <div><Button kind="link" press={press} onPress={nothing}>{text}</Button></div>;

export function AirportsPart({ tab, begin, words, few, start, first, how }: AirportsData & AirportsWords) {
  const [value, setValue] = useState(tab?.first ?? ''), [asked, setAsked] = useState(0);
  const head = (id: string, title: string, told: HowFacts, sub?: string | null) => <div className="wl-page-insights__head"><h2 className="wl-page-logbook__title" id={id}>{title}</h2><How {...told} said={how} />{sub && <p className="wl-page-insights__sub">{sub}</p>}</div>;
  const button = begin && <div data-v="log.empty"><Button press="log.start" onPress={nothing}>{start}</Button></div>;
  if (!tab) return <div className="wl-page-logbook__group"><Sentence>{first}</Sentence>{button}</div>;
  const { top, map, airports: { rows, none, how: howList }, routes } = tab, there = rows.find((a) => a.code === value), firsts = rows.slice(0, few.airports);
  return (
    <>
      <div className="wl-page-logbook">
        <section className="wl-page-logbook__all" aria-labelledby="airports" data-v="ap.top">
          <h2 className="wl-page-insights-airports__title" id="airports">{top.title}</h2>
          {top.say && <p className="wl-page-insights-airports__say">{top.say}</p>}
          {top.note && <p className="wl-page-insights__sub">{top.note}</p>}
        </section>
        {there && (
          <section className="wl-page-logbook__wide wl-page-insights__section" aria-labelledby="map">
            {head('map', map.title, map.how, map.sub)}
            <div data-v="ap.map"><Globe {...map.globe} value={value} said={there.said} asked={asked} onChoose={setValue} /></div>
            {map.note && <p className="wl-page-insights__sub">{map.note}</p>}
          </section>
        )}
        <div className="wl-page-logbook__narrow wl-page-insights-airports__beside">
          <section className="wl-page-insights__section" aria-labelledby="airport-list">
            {head('airport-list', words.list, howList)}
            {none && <p className="wl-page-logbook__quiet">{none}</p>}
            <ul data-v="ap.list" tabIndex={-1}>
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
          {routes && (
            <section className="wl-page-insights__section" aria-labelledby="routes">
              {head('routes', words.routes, routes.how, routes.rows.length ? routes.sub : null)}
              <div data-v="ap.routes">
                {routes.rows.length === 0 && <p className="wl-page-logbook__quiet">{words.noRoute}</p>}
                <ul tabIndex={-1}>
                  {routes.rows.slice(0, few.routes).map((r) => (
                    <li className="wl-page-insights-airports__route" key={r.id}>
                      <b className="wl-page-insights-airports__code">{r.route}</b>
                      <span className="wl-page-insights-airports__cell">{r.flights}</span>
                      <span className="wl-page-insights-airports__cell"><span className={r.recorded ? 'wl-page-insights-airports__figure' : 'wl-page-logbook__quiet'}>{r.block}</span> {r.under.map((text) => <Under key={text}>{text}</Under>)}</span>
                      {r.names && <span className="wl-page-insights-airports__under wl-page-insights-airports__names">{r.names}</span>}
                    </li>
                  ))}
                </ul>
              </div>
              {routes.rows.length > few.routes && <All press="ap.routes.all" text={words.all} />}
            </section>
          )}
        </div>
      </div>
      {button}
    </>
  );
}

export function OneAirportPart({ one: { code, name, visits, filed, figures, taxi, how: told }, city, words, how }: OneAirportData & AirportsWords) {
  return (
    <div className="wl-page-logbook">
      <section className="wl-page-logbook__all wl-page-insights__section" aria-labelledby="one-airport">
        <div className="wl-page-insights__head"><div><Button kind="link" icon="chevron-left" press="ap.back" onPress={nothing}>{words.back}</Button></div>{figures.length > 0 && <How {...told} said={how} />}</div>
        <div className="wl-page-insights-airports__place" data-v="ap.one">
          <svg className="wl-page-insights-airports__city" viewBox="0 0 400 120" aria-hidden="true" focusable="false"><use href={`#${city}`} xlinkHref={`#${city}`} width="400" height="120" /></svg>
          <h2 className="wl-page-insights-airports__title" id="one-airport" tabIndex={-1}>{code}</h2>
          {name && <p className="wl-page-insights-airports__say">{name}</p>}
          <p className="wl-page-insights__sub">{visits}</p>
          {filed && <p className="wl-page-insights__sub">{filed}</p>}
        </div>
        {figures.length > 0 && (
          <ul className="wl-page-insights-airports__values">
            {figures.map(({ id, note, sign, ...f }) => <li key={id}><Value wire={id === 'g' ? 'ins.g' : 'ap.one.figures'} {...f} state={sign ? 'sign' : 'ok'} sign={sign} />{note && <p className="wl-page-insights-airports__under">{note}</p>}</li>)}
          </ul>
        )}
      </section>
      <section className="wl-page-logbook__all wl-page-insights__section" aria-labelledby="taxi">
        <div className="wl-page-insights__head"><h2 className="wl-page-logbook__title" id="taxi">{words.taxi}</h2><How {...taxi.how} said={how} />{taxi.sub && <p className="wl-page-insights__sub">{taxi.sub}</p>}</div>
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
