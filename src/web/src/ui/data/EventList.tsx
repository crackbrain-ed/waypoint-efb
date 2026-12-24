import { Icon } from '../base/Icon.tsx';

export interface ListedEvent {
  id: string;
  /** Its kind by a sign; `note` says it in words. */
  icon?: string;
  name: string;
  /** "today, 10:00Z to 13:00Z", "until 31 Jan". */
  when: string;
  /** Kind, points and what it asks for. */
  note?: string;
  airports?: readonly { code: string; /** What a press on it does. */ label: string }[];
  /** Its own page can be opened. */
  opens?: boolean;
}
export interface EventListProps {
  rows: readonly ListedEvent[];
  /** The airport that is chosen now. */
  picked?: string | null;
  onPick?: (code: string) => void;
  onOpen?: (id: string) => void;
  press: { airport: string; open: string };
}

/** Events, one per row, with the airports they are at. Without one nothing is drawn. */
export function EventList({ rows, picked, onPick, onOpen, press }: EventListProps) {
  if (rows.length === 0) return null;
  return (
    <ul>
      {rows.map((e) => (
        <li className="wl-event-list__row" key={e.id}>
          <span className="wl-event-list__sign"><Icon name={e.icon ?? 'calendar'} /></span>
          {e.opens && onOpen
            ? <button type="button" className="wl-event-list__name wl-event-list__open" data-press={press.open} onClick={() => onOpen(e.id)}><span>{e.name}</span><Icon name="external" size={18} /></button>
            : <span className="wl-event-list__name">{e.name}</span>}
          <span className="wl-event-list__time">{e.when}</span>
          {e.note && <span className="wl-event-list__note">{e.note}</span>}
          {e.airports && e.airports.length > 0 && (
            <span className="wl-event-list__places">
              {e.airports.map((a) => (onPick
                ? <button type="button" className="wl-event-list__place" data-press={press.airport} aria-pressed={picked === a.code} aria-label={a.label} key={a.code} onClick={() => onPick(a.code)}>{a.code}</button>
                : <span key={a.code}>{a.code}</span>))}
            </span>
          )}
        </li>
      ))}
    </ul>
  );
}
