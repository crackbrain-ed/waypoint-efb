import { Icon } from '../base/Icon.tsx';

export interface ListedFlight {
  id: string;
  route: string;
  /** What its airports are called, on a line of its own. */
  names?: string;
  date: string;
  aircraft: string;
  /** The landing: its figure and what stands behind it, "150 ft/min, good". Without a figure a word: "Not recorded". */
  figure: string;
  rate?: string;
  recorded: boolean;
  /** A second line under each: block time, registration and callsign, score. */
  under?: { date?: string; aircraft?: string; figure?: string };
  /** Where the flight comes from, when it was not flown with wayPoint. */
  mark?: string;
  /** It has a page of its own. */
  opens: boolean;
}
export interface FlightListProps { rows: readonly ListedFlight[]; press: string; onOpen: (id: string) => void }

const Under = ({ text }: { text?: string }) => (text ? <span className="wl-flight-list__under">{text}</span> : null);

/** Flights, one per row. In a narrow place, as on a phone, the day and the aircraft stand under the route. */
export function FlightList({ rows, press, onOpen }: FlightListProps) {
  return (
    <ul className="wl-flight-list">
      {rows.map((f) => {
        const cells = (
          <>
            <span className="wl-flight-list__route">{f.route}<Under text={f.names} /><Under text={f.mark} /></span>
            <span className="wl-flight-list__quiet wl-flight-list__date">{f.date}<Under text={f.under?.date} /></span>
            <span className="wl-flight-list__quiet wl-flight-list__aircraft">{f.aircraft}<Under text={f.under?.aircraft} /></span>
            <span className={f.recorded ? 'wl-flight-list__landing' : 'wl-flight-list__landing wl-flight-list__quiet'}>
              <span className={f.recorded ? 'wl-flight-list__figure' : undefined}>{f.figure}</span>{f.rate && <>{' '}<span className="wl-flight-list__rate">{f.rate}</span></>}<Under text={f.under?.figure} />
            </span>
          </>
        );
        return (
          <li key={f.id}>
            {f.opens ? <button type="button" className="wl-flight-list__row wl-flight-list__row--opens" data-press={press} onClick={() => onOpen(f.id)}>{cells}<span className="wl-flight-list__go"><Icon name="chevron-right" size={18} /></span></button>
              : <div className="wl-flight-list__row">{cells}</div>}
          </li>
        );
      })}
    </ul>
  );
}
