// The recorder of the flight, beside the apps: what it does, since when, and what begins and ends it. That it fails has its own line over
// every page.
import { endOf } from '../flightEnd.ts';
import type { Snapshot } from '../state.ts';
import { formatAge, formatTime } from '../wire/format.ts';
import { live } from '../wire/select.ts';
import { row, type StageRow } from './more.ts';
import { asRead } from './starting.ts';

function stateOf(s: Snapshot, lost: boolean): string {
  const state = live.recorder(s), at = live.recorderSavedAt(s), gap = live.interruption(s);
  if (state === 'failed') return 'Not saving';
  // Without the core an age would stand still.
  if (state === 'recording') return at && !lost ? `Tracking, saved ${formatAge(at, live.now(s))}` : 'Tracking';
  if (gap) return `Kept, up to ${formatTime(gap.at)}`;
  return state !== 'waiting' && live.status(s) === 'completed' ? 'Saved' : 'Waiting';
}

const STOPS = 'It stops when you are parked with engines off.';
function noteOf(s: Snapshot): string | null {
  const state = live.recorder(s), gap = live.interruption(s), startedAt = live.startedAt(s);
  if (state === 'failed') return null;
  if (gap) return gap.recordingSince ? `Again since ${formatTime(gap.recordingSince)}. ${STOPS}` : null;
  if (!live.flightId(s) || live.status(s) === 'completed' || !live.active(s)) return 'wayPoint tracks from engine start.';
  return state === 'recording' && startedAt ? `Since ${formatTime(startedAt)}. ${endOf(s) === 'parkedElsewhere' ? 'It stops once the flight is over.' : STOPS}` : null;
}

export function trackingRow(s: Snapshot, lost: boolean): StageRow {
  const note = noteOf(s);
  return row('more.tracking', 'Flight tracking', `${asRead(s, lost, stateOf(s, lost))}.${note ? ` ${note}` : ''}`);
}
