// The Logbook, its first tab: before the next flight, and where to fly.
import type { PressRow } from '../rows.ts';

export const logbookGo = {
  'ins.go.plan': { on: '"Plan it" at a flight of Fly next', does: 'open Fly with the two airports filled in; nothing is planned or booked', who: 'all' },
} as const satisfies Record<string, PressRow>;
