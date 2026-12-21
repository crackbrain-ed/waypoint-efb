import { useRef, type CSSProperties } from 'react';
import type { Band } from '../flightBand.ts';
import type { Ends } from '../flightPage.ts';
import type { OpenLeg as Leg } from '../openLeg.ts';
import { GateChip } from './GateChip.tsx';
import { Icon } from './Icon.tsx';
import { OpenLeg } from './OpenLeg.tsx';

/** The word of the gates' row for where the flight is: short, it shares the row with the gates. */
const here: Record<Leg['leg'], string> = {
  prepare: 'Stand', taxiOut: 'Taxi out', climb: 'Climb', cruise: 'Cruise', descent: 'Descent', approach: 'Approach', taxiIn: 'Taxi in',
  onStand: 'Parked', unknown: 'Not known',
};

/** The whole flight in one row: what is behind as folded gates, the open leg, and the gates to come. */
export function FlightBand({ band, leg, callsign, route, ends, type, letterAt, onDebrief, up }: {
  band: Band; leg: Leg; callsign: string | null; route: string | null; ends: Ends; type: string | null; letterAt: string | null; onDebrief: (() => void) | null;
  /** The boarding pass over it was just torn off. */
  up?: boolean;
}) {
  // A gate folds in only where this page saw it passed: not on opening the page.
  const first = useRef(leg.leg);
  const behind = band.gates.filter((g) => g.state === 'done' || g.state === 'missed');
  const ahead = band.gates.filter((g) => g.state === 'todo');
  const next = band.gates.find((g) => g.state === 'next');
  const all = behind.length + ahead.length + (next ? 1 : 0);
  return (
    <section className="ol-band" aria-label="Your flight, now and next" data-up={up ? '' : undefined}>
      <div className="ol-legs" style={{ '--gates': all + 1 } as CSSProperties}>
        {behind.map((g, i) => <GateChip gate={g} key={g.id} fresh={i === behind.length - 1 && first.current !== leg.leg} />)}
        <span className="ol-here"><Icon name={leg.icon} />{here[leg.leg]}</span>
        {next && <GateChip gate={next} alignEnd={behind.length > 2} />}
        <OpenLeg key={leg.leg} leg={leg} band={band} callsign={callsign} route={route} ends={ends} type={type} letterAt={letterAt} onDebrief={onDebrief} />
        {ahead.map((g, i) => <GateChip gate={g} key={g.id} alignEnd={i >= ahead.length - 3} />)}
      </div>
    </section>
  );
}
