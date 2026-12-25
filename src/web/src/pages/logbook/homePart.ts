// The sections of Insights under the last flight, in their order. Each registers itself with a file of its own, pages/logbook/homeParts/<name>.ts:
// { id, load }, and gets what a tab gets. Nothing of today's page is left while You has its own part: that holds the muted notes.
import type { Tab } from '../../book.ts';
import type { Insights } from '../../state.ts';
import { gathered, type Part } from '../registry.ts';
import type { TabProps } from './tab.ts';

export type HomeId = 'last20' | 'form' | 'focus' | 'next' | 'passport' | 'rhythm';
export interface HomeEntry extends Part<TabProps> { id: HomeId }

/** Two of them share a row: seven columns of twelve and five. On a narrow page each has its own. */
export const homeOrder: readonly { id: HomeId; wide: boolean }[] = [
  { id: 'last20', wide: true }, { id: 'form', wide: false }, { id: 'focus', wide: false }, { id: 'next', wide: true }, { id: 'passport', wide: true }, { id: 'rhythm', wide: false },
];
const all: readonly HomeEntry[] = gathered(import.meta.glob<{ default: HomeEntry }>('./homeParts/*.ts', { eager: true }));
export const homeFor = (id: HomeId): HomeEntry | undefined => all.find((e) => e.id === id);

/** What is gone of today's sections: the last flight, and each that has a new one. The muted notes stay until You has them. Null: none is left to show. */
export function leftOfToday(view: Insights, isBuilt: (tab: Tab) => boolean, has: (id: HomeId) => boolean = (id) => !!homeFor(id)): readonly string[] | null {
  if (view.flights === 0) return null;
  const there = homeOrder.filter(({ id }) => has(id)).map(({ id }) => id), muted = isBuilt('you') || view.coaching.muted.length === 0;
  return muted && there.length === homeOrder.length ? null : ['last', ...there, ...(isBuilt('you') ? ['muted'] : [])];
}
