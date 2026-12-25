// The events: the line in the foot, the link on Fly, and the page.
import type { PcPage } from '../../onThePc.ts';
import type { PressRow } from '../rows.ts';

interface Page { page: PcPage }

export const events = {

  'evt.turn': { on: 'The globe: drag, arrow keys, plus, minus, an airport on it', does: 'turn the globe, or choose an airport', who: 'all' },
  'evt.larger': { on: 'Plus beside the globe', does: 'make it larger', who: 'all' },
  'evt.smaller': { on: 'Minus beside the globe', does: 'make it smaller', who: 'all' },
  'evt.again': { on: 'Button "Try again" where the events could not be read', does: 'ask wayPoint for them again', who: 'all' },
} as const satisfies Record<string, PressRow>;
