// The header's line: the callsign, from and to, who flies it with what, and the time. The online state has its own file (net.ts).
import { callsignOf, endsOf, headerMeta } from '../flightPage.ts';
import type { Snapshot } from '../state.ts';
import { formatTime } from '../wire/format.ts';
import { live } from '../wire/select.ts';

export interface StageHead { callsign: string | null; from: string | null; to: string | null; free: string | null; meta: string; clock: string }

export function headOf(s: Snapshot): StageHead {
  const { from, to } = endsOf(s);
  return { callsign: callsignOf(s), from, to, free: live.flightId(s) && !from && !to ? 'Free flight' : null, meta: headerMeta(s).replaceAll(' · ', ', '), clock: formatTime(live.now(s)) };
}
