// What the tab Aircraft and the page of one type both have: a section with how it is measured, the airframes, and the fuel.
import { useRef, type ReactNode } from 'react';
import { FEW, tables, words, type AircraftTab } from '../../stage/insights/aircraft.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Value } from '../../ui/base/Value.tsx';
import { FigureTable } from '../../ui/data/FigureTable.tsx';
import type { HowMeasuredProps } from '../../ui/data/HowMeasured.tsx';
import { Safe } from '../Safe.tsx';
import { Measured } from './Measured.tsx';
import { useKept } from './useKept.ts';
import { withWays } from './Ways.tsx';

export function Section({ id, title, place, how, sub, at, children }: { id: string; title: string; place: 'all' | 'wide' | 'narrow'; how?: Pick<HowMeasuredProps, 'title' | 'measure'>; sub?: string | null; /** Measures its width. */ at?: (place: HTMLElement) => () => void; children: ReactNode }) {
  return (
    <section className={`wl-page-logbook__${place} wl-page-insights__section`} aria-labelledby={id} ref={at}>
      <div className="wl-page-insights__head">
        <h2 className="wl-page-logbook__title" id={id}>{title}</h2>
        {how && <Measured {...how} />}
        {sub && <p className="wl-page-insights__sub">{sub}</p>}
      </div>
      <Safe part={`logbook.${id}`}>{children}</Safe>
    </section>
  );
}

export function Airframes({ rows, sub, how }: AircraftTab['airframes']) {
  const [all, setAll] = useKept('airframes', false), list = useRef<HTMLDivElement>(null);
  return (
    <Section id="airframes" title={words.airframes} place="all" how={how} sub={sub}>
      <div data-v="ac.airframes" ref={list} tabIndex={-1}><FigureTable label={words.airframes} {...tables.airframes} rows={withWays(all ? rows : rows.slice(0, FEW))} /></div>
      {!all && rows.length > FEW && <div><Button kind="quiet" press="ac.airframes.all" onPress={() => { list.current?.focus(); setAll(true); }}>{words.all}</Button></div>}
    </Section>
  );
}
export const Fuel = ({ plan, why, sub, how }: AircraftTab['fuel']) => <Section id="fuel" title={words.fuel} place="all" how={how} sub={sub}>{plan && <Value wire="ac.fuel" {...plan} />}<p data-v="ac.fuel.why">{why}</p></Section>;
