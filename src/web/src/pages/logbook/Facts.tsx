// Lines of a name, what it was and the day of it: the marks on You, and a year. One that is a flight opens it.
import type { ReactNode } from 'react';
import type { Fact } from '../../stage/insights/year.ts';
import { Ways } from './Ways.tsx';

const Line = ({ name, value, ways, when, note }: Fact) => (
  <><span className="wl-page-insights-you__quiet">{name}</span><b><Ways text={value} ways={ways} /></b>{when && <span className="wl-page-insights-you__quiet">{when}</span>}{note && <span className="wl-page-insights-you__quiet wl-page-insights-you__more">{note}</span>}</>
);

/** `wires`: a line with an id of its own. */
export function Facts({ facts, wires = {}, onOpen }: { facts: readonly Fact[]; wires?: Record<string, string>; onOpen?: (flight: string) => void }): ReactNode {
  return facts.map((f) => (
    <li key={f.id} data-v={wires[f.id]}>
      {f.flight && onOpen ? <button type="button" className="wl-page-insights-you__line" data-press="you.mark" onClick={() => onOpen(f.flight!)}><Line {...f} /></button> : <div className="wl-page-insights-you__line"><Line {...f} /></div>}
    </li>
  ));
}
