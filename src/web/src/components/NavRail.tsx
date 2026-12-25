import { createContext, useContext, type MouseEvent } from 'react';
import type { OwnPage, PageId } from '../page.ts';
import type { Snapshot } from '../state.ts';
import { navFoot } from '../viewModel.ts';
import { Mark } from './Mark.tsx';
import { Icon } from './Icon.tsx';

export type { OwnPage };
/** What a place opens on arrival. */
export interface OpenOnArrival {
  /** In Settings: this plugin's row in Plugins, and whether its service refused the key saved for it. */
  plugin?: string; refused?: boolean;
  /** Its row in Plugins, also where it has one in Accounts: it is off, and is switched on there. */
  switched?: boolean;
  /** In Flows: the line that takes the focus; `back` where the pilot comes back to the press they left by. */
  line?: string; back?: boolean;
}
/** Goes to one of the four places from any page's nav rail; null is Fly. */
export const PlacesContext = createContext<(page: OwnPage | null, then?: OpenOnArrival) => void>(() => {});

/** What the page that opens is to open on arrival, and that it has done so. The new pages take it from here. `arrived` counts the presses that
    went to a place, also to the one that is shown. */
export const ArrivalContext = createContext<{ opening: OpenOnArrival | null; arrived: number; onOpened: () => void }>({ opening: null, arrived: 0, onOpened: () => {} });

const items: [icon: string, label: string, page: OwnPage | null][] = [
  ['plane', 'Fly', null], ['flows', 'Flows', 'flows'], ['logbook', 'Logbook', 'logbook'], ['settings', 'Settings', 'settings'],
];

/** The four places are always open, during a flight too; only a lock closes them. */
export function NavRail({ snapshot, page = 'flight', locked }: { snapshot: Snapshot | null; page?: PageId; locked?: boolean }) {
  const go = useContext(PlacesContext);
  const foot = snapshot ? navFoot(snapshot) : null;
  const current: OwnPage | null = page === 'flows' || page === 'logbook' || page === 'settings' ? page : null;
  // In-page links: a reload would drop the token and lock the page.
  const press = (to: OwnPage | null) => (event: MouseEvent) => {
    event.preventDefault();
    go(to);
  };
  return (
    <nav className="wp-app__nav wp-nav-rail" aria-label="Main">
      <span className="wp-nav-rail__mark" role="img" aria-label="wayPoint"><Mark /></span>
      <ul className="wp-nav-rail__list">
        {items.map(([icon, label, to]) => (
          <li key={label}>
            {locked ? <a className="wp-nav-rail__item" aria-disabled="true"><Icon name={icon} />{label}</a>
              : <a className="wp-nav-rail__item" href="#" aria-current={current === to ? 'page' : undefined} onClick={press(to)}><Icon name={icon} />{label}</a>}
          </li>
        ))}
      </ul>
      {foot && (
        <div className="wp-nav-rail__foot" data-status={foot.status}>
          {foot.icon && <Icon name={foot.icon} />}
          <span className="wp-nav-rail__sim">{foot.name}</span>
          <span className="wp-nav-rail__state">{foot.state}</span>
        </div>
      )}
    </nav>
  );
}
