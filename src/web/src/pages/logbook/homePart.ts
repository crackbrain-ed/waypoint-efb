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

/** One has a row to itself, or two share it: seven columns of twelve and five. On a narrow page each has its own. */
export const homeOrder: readonly { id: HomeId; width: 'all' | 'wide' | 'narrow' }[] = [
  { id: 'focus', width: 'all' }, { id: 'go', width: 'all' }, { id: 'answers', width: 'all' },
  { id: 'last20', width: 'wide' }, { id: 'form', width: 'narrow' }, { id: 'rhythm', width: 'narrow' },
];
const all: readonly HomeEntry[] = gathered(import.meta.glob<{ default: HomeEntry }>('./homeParts/*.ts', { eager: true }));
export const homeFor = (id: HomeId): HomeEntry | undefined => all.find((e) => e.id === id);
