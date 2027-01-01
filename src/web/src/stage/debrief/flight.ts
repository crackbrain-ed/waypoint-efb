import { overOnStand } from '../../flightEnd.ts';
import type { Snapshot } from '../../state.ts';
import { live } from '../../wire/select.ts';
import { parkedOff } from '../parkedOff.ts';

/** Which flight the core tells of, or null. */
export const flightOf = (s: Snapshot): string | null => live.flightId(s) ?? null;
/** The flight that has ended and is not closed yet: only that one has a report, an end of the connection and the ways on. */
/** Its debrief has the button "Done": a question of its end, its report after a restart and the warning of the disconnect have other ones. */
export const doneIsThere = (s: Snapshot): boolean => overOnStand(s) && !live.endQuestion(s) && !live.report(s)?.afterRestart && !parkedOff(s, false)?.ways;
export const ownEnded = (s: Snapshot): string | null => (overOnStand(s) ? flightOf(s) : null);
