// The ways between the places, and what a place opens on arrival.
import { createContext } from 'react';
import type { OwnPage } from './page.ts';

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
