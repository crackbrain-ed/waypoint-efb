// What the tab Aircraft and the page of one type both have: a section with how it is measured, the airframes, and the fuel.
import type { ReactNode } from 'react';
import { words, type AircraftTab } from '../../stage/insights/aircraft.ts';
import { Value } from '../../ui/base/Value.tsx';
import { FlightList } from '../../ui/data/FlightList.tsx';
import type { HowMeasuredProps } from '../../ui/data/HowMeasured.tsx';
import { Measured } from './Measured.tsx';

export function Section({ id, title, place, how, sub, at, children }: { id: string; title: string; place: 'all' | 'wide' | 'narrow'; how?: Pick<HowMeasuredProps, 'title' | 'measure'>; sub?: string | null; /** Measures its width. */ at?: (place: HTMLElement) => () => void; children: ReactNode }) {
  return (
    <section className={`wl-page-logbook__${place} wl-page-insights__section`} aria-labelledby={id} ref={at}>
      <div className="wl-page-insights__head">
        <h2 className="wl-page-logbook__title" id={id}>{title}</h2>
        {how && <Measured {...how} />}
        {sub && <p className="wl-page-insights__sub">{sub}</p>}
      </div>
      {children}
    </section>
  );
}

const none = () => {};
export const Airframes = ({ rows, sub, how }: AircraftTab['airframes']) => <Section id="airframes" title={words.airframes} place="wide" how={how} sub={sub}><div data-v="ac.airframes"><FlightList rows={rows} press="" onOpen={none} /></div></Section>;
export const Fuel = ({ plan, why, sub, how }: AircraftTab['fuel']) => <Section id="fuel" title={words.fuel} place="narrow" how={how} sub={sub}>{plan && <Value wire="ac.fuel" {...plan} />}<p data-v="ac.fuel.why">{why}</p></Section>;
