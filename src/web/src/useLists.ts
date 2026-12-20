// The airline's lists as the page holds them: fetched when the snapshot says they changed. What the core holds is shown when
// Fly opens; vAMSYS is read when the pilot has Fly in front of them with vAMSYS chosen, or presses (useFly.ts).
import { useEffect, useState } from 'react';
import type { ListCalls } from './answer.ts';
import type { AirlineLists } from './state.ts';

export function useLists(calls: ListCalls, wanted: boolean, stamp: string | undefined) {
  const [view, setView] = useState<AirlineLists | null>(null);
  const [problem, setProblem] = useState<string | null>(null);
  const take = (asked: Promise<AirlineLists>) => {
    setProblem(null);
    asked.then(setView, (e: Error) => setProblem(e.message));
  };
  useEffect(() => {
    if (wanted && stamp !== undefined && stamp !== view?.version) take(calls.view());
  }, [wanted, stamp]);
  return {
    view, problem,
    /** vAMSYS was chosen: a reading of the last minutes serves. */
    chosen: () => take(calls.read(false)),
    again: () => take(calls.read(true)),
    show: () => take(calls.show()),
    choose: () => take(calls.choose()),
    jumpseat: (icao: string, notThrough = false) => take(calls.jumpseat(icao, notThrough)),
    aircraft: (row: { to: string; callsign: string | null; departs: string | null }) => {
      if (view) take(calls.aircraft(row.to, row.callsign, row.departs, view.version));
    },
  };
}
