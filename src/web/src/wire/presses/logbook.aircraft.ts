// The Logbook: the aircraft, and one type.
import type { PressRow } from '../rows.ts';

export const logbookAircraft = {
  'ac.open': { on: 'A type under "Your types"', does: 'show the type', who: 'all' },
  'ac.airframes.all': { on: '"Show all" under the airframes', does: 'show all of them', who: 'all' },
  'ac.back': { on: '"Aircraft" over one type', does: 'go back to the aircraft', who: 'all' },
  'ac.landing': { on: 'A flight in the chart of one type', does: 'choose it; a second press opens its debrief', who: 'all' },
} as const satisfies Record<string, PressRow>;
