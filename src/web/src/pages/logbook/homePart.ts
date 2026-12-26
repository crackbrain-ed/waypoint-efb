// The sections of Insights under the last flight, in their order. Each registers itself with a file of its own, pages/logbook/homeParts/<name>.ts:
// { id, load }, and gets what a tab gets. The muted notes are on You.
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
