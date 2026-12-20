// The airline's lists as the page holds them: fetched when the snapshot says they changed. What the core holds is shown when
// Fly opens; vAMSYS is read when the pilot has Fly in front of them with vAMSYS chosen, or presses (useFly.ts).
import { useEffect, useState } from 'react';
import type { ListCalls } from './answer.ts';
import type { AirlineLists } from './state.ts';

type AircraftRow = { to: string; callsign: string | null; departs: string | null };

export function useLists(calls: ListCalls, wanted: boolean, stamp: string | undefined) {
  const [view, setView] = useState<AirlineLists | null>(null);
  const [problem, setProblem] = useState<string | null>(null);
  // The press on a flight's aircraft by itself: what the list says later does not take its refusal away.
  const [aircraft, setAircraft] = useState<{ row: AircraftRow; problem: string | null } | null>(null);
  const take = (asked: Promise<AirlineLists>) => {
    setProblem(null);
    asked.then(setView, (e: Error) => setProblem(e.message));
  };
  useEffect(() => {
    if (wanted && stamp !== undefined && stamp !== view?.version) take(calls.view());
  }, [wanted, stamp]);
  return {
    view, problem,
    /** The read of a flight's aircraft that runs or was refused; null once it was answered. */
    aircraftAsked: aircraft,
    /** vAMSYS was chosen: a reading of the last minutes serves. */
    chosen: () => take(calls.read(false)),
    again: () => take(calls.read(true)),
    show: () => take(calls.show()),
    choose: () => take(calls.choose()),
    jumpseat: (icao: string, notThrough = false) => take(calls.jumpseat(icao, notThrough)),
    aircraft: (row: AircraftRow) => {
      if (!view) return;
      const mine = { row, problem: null };
      setProblem(null);
      setAircraft(mine);
      const over = (then: typeof aircraft) => setAircraft((now) => (now === mine ? then : now));
      calls.aircraft(row.to, row.callsign, row.departs, view.version).then((v) => { setView(v); over(null); }, (e: Error) => over({ row, problem: e.message }));
    },
  };
}
