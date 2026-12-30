import { isOver } from '../../flightScreen.ts';
import type { Snapshot } from '../../state.ts';
import { live } from '../../wire/select.ts';

/** Which flight the core tells of, or null. */
export const flightOf = (s: Snapshot): string | null => live.flightId(s) ?? null;
/** The flight that has ended and is not closed yet: only that one has a report, an end of the connection and the ways on. */
export const ownEnded = (s: Snapshot): string | null => (isOver(live.status(s)) && !live.closed(s) ? live.flightId(s) ?? null : null);
