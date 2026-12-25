// The events: the line in the foot, the link on Fly, and the page.
import type { ValueRow } from '../rows.ts';

export const events = {

  'evt.way': { shows: 'What counts for the flight, at its two airports', reads: ['events.airline', 'events.network', 'live.landingAbout'], shape: ['stage/events.ts'], missing: 'hide', pace: 'press' },
} as const satisfies Record<string, ValueRow>;
