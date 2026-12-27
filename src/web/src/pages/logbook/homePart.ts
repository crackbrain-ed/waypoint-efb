// The sections of Insights under the last flight, in their order. Each registers itself with a file of its own, pages/logbook/homeParts/<name>.ts:
// { id, load }, and gets what a tab gets. The muted notes are on You.
import { gathered, type Part } from '../registry.ts';
import type { Insights } from '../../state.ts';
import type { TabProps } from './tab.ts';

export type HomeId = 'answers' | 'last20' | 'form' | 'focus' | 'go' | 'rhythm';
export interface HomeEntry extends Part<TabProps> {
  id: HomeId;
  /** Whether there is anything to say. Left out: always. */
  shown?: (view: Insights) => boolean;
}

/** Two of them share a row: seven columns of twelve and five. "Your flights answer" and the next flight have a whole one, and on a narrow page each has. */
export const homeOrder: readonly { id: HomeId; wide: boolean | 'all' }[] = [
  { id: 'answers', wide: 'all' },
  { id: 'last20', wide: true }, { id: 'form', wide: false }, { id: 'focus', wide: false }, { id: 'go', wide: 'all' }, { id: 'rhythm', wide: false },
];
const all: readonly HomeEntry[] = gathered(import.meta.glob<{ default: HomeEntry }>('./homeParts/*.ts', { eager: true }));
export const homeFor = (id: HomeId): HomeEntry | undefined => all.find((e) => e.id === id);
