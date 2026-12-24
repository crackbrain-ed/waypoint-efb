import { Icon } from '../base/Icon.tsx';

export interface EventLineProps {
  event: { name: string; when: string };
  /** What the press does, for who can't see where it leads: "opens Events". */
  opens: string;
  wire?: string;
  press: string;
  onOpen: () => void;
}

/** One event at an airport, in one line above its weather. A long name is cut to the eye and read out in full. A phone has no room for it. */
export function EventLine({ event, opens, wire, press, onOpen }: EventLineProps) {
  return (
    <button type="button" className="wl-event-line" data-v={wire} data-press={press} onClick={() => onOpen()}>
      <Icon name="calendar" size={18} />
      <span className="wl-event-line__name">{event.name}</span>
      <span className="wl-event-line__when">{event.when}</span>
      <span className="wl-said">, {opens}</span>
    </button>
  );
}
