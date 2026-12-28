import { Icon } from '../base/Icon.tsx';
import { useWidth } from '../lib/width.ts';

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
  /** Where the flight comes from, when it was not flown with wayPoint, or where it was going, when it ended elsewhere. */
  mark?: string;
  /** It has a page of its own. */
  opens: boolean;
}
/** A flight in columns: `date` and `aircraft` are the two lines under its route, `rate` the one under its landing. */
export interface FlightInColumns extends ListedFlight {
  /** What stood out on it. */
  stood: string;
  block: string;
  /** A number, or without `scored` a word in its place. */
  score: string;
  scored: boolean;
}
interface Pressed { press: string; onOpen: (id: string) => void }
/** With `columns`, the names over them, each flight has what stood out, its block time and its score in columns of their own. */
export type FlightListProps = Pressed & ({ rows: readonly ListedFlight[]; columns?: undefined } | { rows: readonly FlightInColumns[]; columns: { flight: string; stood: string; block: string; landing: string; score: string } })

const Under = ({ text }: { text?: string }) => (text ? <span className="wl-flight-list__under">{text}</span> : null);

/** In a list narrower than this, on a phone or in half a page, the day and the aircraft stand under the route. */
const NARROW = 640;
/** And with columns of their own. */
const NARROW_COLUMNS = 760;

function Columns({ rows, columns, press, onOpen }: Extract<FlightListProps, { columns: object }>) {
  const [place, width] = useWidth<HTMLDivElement>(), narrow = width !== null && width < NARROW_COLUMNS, said = (text: string) => <span className="wl-said">{text} </span>;
  return (
    <div className="wl-flight-list" data-columns={narrow ? 'narrow' : 'wide'} ref={place}>
      {/* Each row says the names of its columns itself. */}
      {!narrow && <div className="wl-flight-list__row wl-flight-list__head" aria-hidden="true">{[columns.flight, columns.stood, columns.block, columns.landing, columns.score].map((text) => <span key={text}>{text}</span>)}</div>}
      <ul>
        {rows.map((f) => {
          const look = (told: boolean) => (told ? undefined : 'quiet'), named = (name: string, text: string) => <>{narrow ? `${name}: ` : said(name)}{text}</>, block = named(columns.block, f.block), score = named(columns.score, f.score), day = <><Under text={f.date} /><Under text={f.aircraft} /></>;
          return (
            <li key={f.id}>
              <button type="button" className="wl-flight-list__row wl-flight-list__row--opens" data-press={press} onClick={() => onOpen(f.id)}>
                <span className="wl-flight-list__route">{f.route}<Under text={f.mark} /><Under text={f.names} />{!narrow && day}</span>
                {narrow && <span className="wl-flight-list__day">{day}</span>}
                <span className="wl-flight-list__stood">{said(columns.stood)}{f.stood}</span>
                {!narrow && <span className="wl-flight-list__cell">{block}</span>}
                <span className="wl-flight-list__cell" data-look={look(f.recorded)}>{said(columns.landing)}<span className={f.recorded ? 'wl-flight-list__figure' : undefined}>{f.figure}</span><Under text={f.rate} />{narrow && <><span className="wl-flight-list__under">{block}</span><span className="wl-flight-list__under">{score}</span></>}</span>
                {!narrow && <span className="wl-flight-list__cell" data-look={look(f.scored)}>{score}</span>}
                <span className="wl-flight-list__go"><Icon name="chevron-right" size={18} /></span>
              </button>
            </li>
          );
        })}
      </ul>
    </div>
  );
}

/** Flights, one per row. */
export function FlightList({ rows, columns, press, onOpen }: FlightListProps) {
  const [place, width] = useWidth<HTMLUListElement>();
  if (columns) return <Columns rows={rows} columns={columns} press={press} onOpen={onOpen} />;
  return (
    <ul className="wl-flight-list" ref={place} data-narrow={(width !== null && width <= NARROW) || undefined}>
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
