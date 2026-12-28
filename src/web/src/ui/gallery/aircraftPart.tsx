import { useState, type ReactNode } from 'react';
import { Button } from '../base/Button.tsx';
import { Sentence } from '../base/Sentence.tsx';
import { Value, type ValueProps } from '../base/Value.tsx';
import { FigureTable, type FigureRow } from '../data/FigureTable.tsx';
import { TrendLine, type TrendLineProps } from '../data/TrendLine.tsx';
import { TypeStrips, type TypeStripsProps } from '../data/TypeStrips.tsx';
import { useShown } from '../lib/shown.ts';
import { Aircraft } from '../line/Aircraft.tsx';
import { drawnNumbers, How, nothing, Numbers, withNumbers, type Way, type HowFacts, type HowWords } from './bookParts.tsx';

/** The tab Aircraft and the page of one type, from data that was worked out once. pages/logbook/aircraftScene.test.ts holds both to the page. */
interface Part { sub: string | null; how: HowFacts }
type Airframes = Part & { rows: FigureRow[] };
type Fuel = Part & { plan: Omit<ValueProps, 'wire'> | null; why: string };
export interface AircraftDrawn {
  left: string | null;
  tab: { top: Record<'title', string> & Record<'say' | 'note', string | null>; rates: Part & { chart: Omit<TypeStripsProps, 'empty'> | null; left: string | null }; types: Part & { rows: (FigureRow & { type: string | null })[] }; airframes: Airframes; fuel: Fuel } | null;
  one: {
    title: string; type: string | null; sub: string; ways: Way[]; figures: (Omit<ValueProps, 'wire' | 'figure'> & { id: string; figure?: string; ways?: Way[]; note?: string })[]; limit: string; how: HowFacts;
    trend: Part & { title: string; chart: Omit<TrendLineProps, 'label' | 'value' | 'press' | 'onPick'> & { label: string } | null; note: string | null }; airframes: Airframes; fuel: Fuel;
  } | null;
}
export interface AircraftData {
  words: Record<'rates' | 'types' | 'meaning' | 'airframes' | 'fuel' | 'back' | 'few' | 'trendFew' | 'all', string>; few: number; tables: Record<'types' | 'airframes', { head: string[]; least: number }>; meaning: { name: string; range: string; text: string }[]; measured: HowWords; first: string; start: string;
  /** The file of each type, and each file once. */
  files: Record<string, string>; drawings: Record<string, string>;
}

const Plane = ({ data, type }: { data: AircraftData; type: string | null }) => <svg className="wl-page-insights-aircraft__plane" viewBox="0 0 384 150" aria-hidden="true"><Aircraft drawing={data.drawings[data.files[type ?? '']]} length={384} x={192} y={148} pitch={0} gear grounded={1} /></svg>;
function Section({ data, id, title, place, how, sub, at, children }: { data: AircraftData; id: string; title: string; place: string; how?: HowFacts; sub?: string | null; at?: (place: HTMLElement) => () => void; children: ReactNode }) {
  return (
    <section className={`wl-page-logbook__${place} wl-page-insights__section`} aria-labelledby={id} ref={at}>
      <div className="wl-page-insights__head"><h2 className="wl-page-logbook__title" id={id}>{title}</h2>{how && <How {...how} said={data.measured} />}{sub && <p className="wl-page-insights__sub">{sub}</p>}</div>
      {children}
    </section>
  );
}
const Frames = ({ data, rows, ...said }: Airframes & { data: AircraftData }) => <Section data={data} {...said} id="airframes" title={data.words.airframes} place="all"><div data-v="ac.airframes" tabIndex={-1}><FigureTable label={data.words.airframes} {...data.tables.airframes} rows={withNumbers(rows.slice(0, data.few))} /></div>{rows.length > data.few && <div><Button kind="quiet" press="ac.airframes.all" onPress={nothing}>{data.words.all}</Button></div>}</Section>;
const Burn = ({ data, plan, why, ...said }: Fuel & { data: AircraftData }) => <Section data={data} {...said} id="fuel" title={data.words.fuel} place="all">{plan && <Value wire="ac.fuel" {...plan} />}<p data-v="ac.fuel.why">{why}</p></Section>;

function Trend({ data, title, sub, chart, note, how }: NonNullable<AircraftDrawn['one']>['trend'] & { data: AircraftData }) {
  const [picked, pick] = useState<string | null>(null), [place, { shown }] = useShown(chart?.points ?? []), { label, ...line } = chart ?? { label: '' };
  const first = [...shown].reverse().find((p) => p.value !== null || p.other), value = shown.some((p) => p.id === picked) ? picked! : first?.id ?? '';
  return (
    <Section data={data} id="type-trend" title={title.replace('#', `${shown.length}`)} place="all" how={how} sub={sub} at={place}>
      <div data-v="ac.type.trend">{chart ? <TrendLine {...line as NonNullable<typeof chart>} label={(n) => label.replace('#', `${n}`)} value={value} press="ac.landing" onPick={pick} onOpen={nothing} /> : <p className="wl-page-insights__empty">{data.words.trendFew}</p>}</div>
      {note && <p className="wl-page-insights__sub">{note}</p>}
    </Section>
  );
}

export function AircraftPart({ data, drawn: { left, tab, one } }: { data: AircraftData; drawn: AircraftDrawn }) {
  const { words } = data, unread = left && <p data-v="log.left">{left}</p>;
  if (one) return (
    <div className="wl-page-logbook">
      <section className="wl-page-logbook__all wl-page-insights__section" aria-labelledby="one-type">
        <div><Button kind="link" icon="chevron-left" press="ac.back" onPress={nothing}>{words.back}</Button></div>
        <div className="wl-page-insights-aircraft__top">
          <div className="wl-page-insights__head"><h2 className="wl-page-insights-aircraft__title" id="one-type" tabIndex={-1}>{one.title}</h2><How {...one.how} said={data.measured} /><p className="wl-page-insights__sub"><Numbers text={one.sub} ways={one.ways} /></p></div>
          <Plane data={data} type={one.type} />
          <div data-v="ac.type">
            <ul className="wl-page-insights-aircraft__figures">{one.figures.map(({ id, note, sign, ways, ...f }) => <li key={id}><Value wire={id === 'landing' ? 'ins.g' : 'ac.type.figures'} {...f} {...drawnNumbers(f.figure, ways)} state={sign ? 'sign' : 'ok'} sign={sign} />{note && <p className="wl-page-insights-aircraft__line">{note}</p>}</li>)}</ul>
            <p className="wl-page-insights-aircraft__limit">{one.limit}</p>
          </div>
        </div>
      </section>
      <Trend data={data} {...one.trend} />
      <Frames data={data} {...one.airframes} />
      <Burn data={data} {...one.fuel} />
    </div>
  );
  if (!tab) return <>{unread}<div className="wl-page-logbook__group" data-v="log.empty"><Sentence>{data.first}</Sentence><Button press="log.start" onPress={nothing}>{data.start}</Button></div></>;
  const { top, rates, types, airframes, fuel } = tab;
  return (
    <>
      {unread}
      <div className="wl-page-logbook">
        <section className="wl-page-logbook__all" aria-labelledby="aircraft" data-v="ac.top">
          <h2 className="wl-page-insights-aircraft__title" id="aircraft">{top.title}</h2>
          {top.say && <p className="wl-page-insights-aircraft__say">{top.say}</p>}
          {top.note && <p className="wl-page-insights__sub">{top.note}</p>}
        </section>
        <Section data={data} id="type-rates" title={words.rates} place="all" how={rates.how} sub={rates.sub}>
          <div data-v="ac.rates">{rates.chart ? <TypeStrips {...rates.chart} empty={words.few} /> : <p className="wl-page-insights__empty">{words.few}</p>}</div>
          {rates.left && <p className="wl-page-insights__sub">{rates.left}</p>}
        </Section>
        <Section data={data} id="types" title={words.types} place="all" how={types.how} sub={types.sub}>
          <div data-v="ac.types"><FigureTable label={words.types} {...data.tables.types} rows={withNumbers(types.rows).map(({ type, ...row }) => ({ ...row, mark: <span className="wl-page-insights-aircraft__mark"><Plane data={data} type={type} /></span> }))} opens={{ press: 'ac.open', onOpen: nothing }} /></div>
        </Section>
        <Section data={data} id="words" title={words.meaning} place="all">
          <ul className="wl-page-insights-aircraft__words">{data.meaning.map((m) => <li key={m.name}><b>{m.name}</b> <span className="wl-page-logbook__quiet">{m.range}</span><p>{m.text}</p></li>)}</ul>
        </Section>
        <Frames data={data} {...airframes} />
        <Burn data={data} {...fuel} />
      </div>
    </>
  );
}
