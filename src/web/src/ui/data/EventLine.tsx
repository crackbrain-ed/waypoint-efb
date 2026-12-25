import { Icon } from '../base/Icon.tsx';

export interface EventLineProps {
  event: { name: string; when: string; /** Whose it is. Left out whole where it has no room. */ who?: string };
  /** What the press does, for who can't see where it leads: "opens Events". */
  opens: string;
  wire?: string;
  press: string;
  onOpen: () => void;
  /** It stands there and can't be pressed now. */
  disabled?: boolean;
}

/** One event at an airport, in one line above its weather. A long name is cut to the eye and read out in full. A phone has no room for it. */
export function EventLine({ event, opens, wire, press, onOpen, disabled }: EventLineProps) {
  return (
    <button type="button" className="wl-event-line" data-v={wire} data-press={press} disabled={disabled} onClick={() => onOpen()}>
      <Icon name="calendar" size={18} />
      <span className="wl-event-line__name">{event.name}</span>
      <span className="wl-event-line__when">{event.when}</span>
      {event.who && <span className="wl-event-line__who"><span className="wl-event-line__word">, {event.who}</span></span>}
      <span className="wl-said">, {opens}</span>
    </button>
  );
}
