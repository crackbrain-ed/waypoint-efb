import { Icon } from '../base/Icon.tsx';
import { Mark } from './Mark.tsx';

export interface Place { id: string; name: string; icon: string }
export interface NavRailProps {
  places: Place[];
  /** The id of the place shown. */
  value: string;
  onPick: (id: string) => void;
  /** The press's id, for the wiring. */
  press: string;
  /** What a screen reader calls the places, and the mark. */
  label: string;
  mark: string;
}

/** The places at the left, at the bottom on a phone. The one shown has bold words and a stroke beside it, so its colour is not its only sign. */
export function NavRail({ places, value, onPick, press, label, mark }: NavRailProps) {
  return (
    <nav className="wl-nav-rail" aria-label={label}>
      <Mark className="wl-nav-rail__mark" label={mark} />
      {places.map(({ id, name, icon }) => (
        <button key={id} type="button" className="wl-nav-rail__place" data-press={press} aria-current={id === value ? 'page' : undefined} onClick={() => onPick(id)}>
          <Icon name={icon} />
          {name}
        </button>
      ))}
    </nav>
  );
}
