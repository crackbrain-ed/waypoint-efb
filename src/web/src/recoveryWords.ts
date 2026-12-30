// What is known of an interrupted flight and what Resume does, in words.
import type { Interruption, Snapshot } from './state.ts';
import { stageName } from './viewModel.ts';
import { formatTime, positionText } from './wire/format.ts';

export function lastPosition(snapshot: Snapshot): string | null {
  const seen = snapshot.flight?.interruption?.lastSeen;
  return seen && seen.latitude !== null && seen.longitude !== null ? positionText(seen.latitude, seen.longitude) : null;
}

/** What nobody can say about it, and why. */
export const cannotTell = {
  simClosed: ['Where the aircraft is now', 'The sim keeps no flight in progress'],
  coreRestart: ['What happened while wayPoint was closed', 'Nothing was recorded then'],
  flightReplaced: ['Whether it is the same flight', "wayPoint goes by the aircraft's position alone"],
};
const gapNotes = {
  simClosed: 'The time without the sim is marked on the flight line as not recorded.',
  coreRestart: 'The time wayPoint was closed is marked on the flight line as not recorded.',
  flightReplaced: 'The time in between is marked on the flight line as not recorded.',
};

/** What Resume does, as the core would do it now. */
export function resumeNote(i: Interruption): string {
  const what = !i.resumeWaits ? 'Resume takes effect at once.'
    : i.elsewhere || i.cause === 'flightReplaced' ? 'Resume waits for your aircraft.' : 'Resume waits for the sim and the aircraft.';
  const since = i.resumeSplits ? ' The flights recorded after this one landed stay as new flights.'
    : i.recordingSince ? ` What has been recorded since ${formatTime(i.recordingSince)} becomes part of this flight.` : '';
  return `${what}${since} ${gapNotes[i.cause]}`;
}

/** "Prepare to Cruise". A stage this page doesn't know is left out. */
export function stagesFlown({ firstStage: first, stageBefore }: Interruption): string {
  const before = stageBefore && stageName(stageBefore);
  return first && before ? [...new Set([stageName(first), before])].filter(Boolean).join(' to ') : 'Not recorded';
}
