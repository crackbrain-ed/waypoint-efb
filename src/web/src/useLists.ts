// The airline's lists as the page holds them: fetched when the snapshot says they changed. What the core holds is shown when
// Fly opens; vAMSYS is read when the pilot has Fly in front of them with vAMSYS chosen, or presses (useFly.ts).
import { useEffect, useState } from 'react';
import { sameRow } from './airlineRows.ts';
import type { ListCalls } from './answer.ts';
import type { AirlineLists } from './state.ts';
import { limitOf, tooEarly, type Wait } from './wait.ts';

type AircraftRow = { to: string; callsign: string | null; departs: string | null };

export function useLists(calls: ListCalls, wanted: boolean, stamp: string | undefined) {
  const [view, setView] = useState<AirlineLists | null>(null);
  const [problem, setProblem] = useState<string | null>(null);
  // Too early to read: for the last press, and for what the view says of itself.
  const [pressed, setPressed] = useState<Wait | null>(null);
  const [limited, setLimited] = useState<Wait | null>(null);
  // The last look at what the core holds failed: whether a reading it told of still runs is not known. A refused press says nothing of that.
  const [unanswered, setUnanswered] = useState(false);
  // The press on a flight's aircraft by itself: what the list says later does not take its refusal away.
  const [aircraft, setAircraft] = useState<{ row: AircraftRow; problem: string | null } | null>(null);
  // The list this opening asked for was answered: what is shown from then on is no older one that is about to be read again.
  const [answered, setAnswered] = useState(false);
  const got = (v: AirlineLists) => {
    setView(v);
    setLimited(limitOf(v));
    setUnanswered(false);
    // Its answer was lost on the way, and the aircraft came after all.
    const { fleet } = v;
    setAircraft((now) => (now?.problem && (fleet?.at === 'ready' || fleet?.at === 'reading') && sameRow(fleet.flight, now.row) ? null : now));
  };
  const take = (asked: Promise<AirlineLists>, look = false, first = false) => {
    setProblem(null);
    asked.then((v) => { got(v); if (first) setAnswered(true); }, (e: Error) => {
      const wait = tooEarly(e);
      if (wait) setPressed(wait);
      else setProblem(e.message);
      if (look) setUnanswered(true);
    });
  };
  useEffect(() => {
    if (wanted && stamp !== undefined && stamp !== view?.version) take(calls.view(), true);
  }, [wanted, stamp]);
  return {
    view, problem, unanswered, answered,
    /** Why vAMSYS may not be read now, for `useWait`. */
    waits: [pressed, limited] as const,
    /** The read of a flight's aircraft that runs or was refused; null once it was answered. */
    aircraftAsked: aircraft,
    /** vAMSYS was chosen: a list that is still young serves. */
    chosen: () => take(calls.read(false), false, true),
    again: () => take(calls.read(true)),
    show: () => take(calls.show()),
    choose: () => take(calls.choose()),
    notices: () => take(calls.notices()),
    /** Switches airline in vAMSYS; the view then says how it went. */
    switchAirline: (id: string, name: string) => { if (calls.switchAirline) take(calls.switchAirline(id, name)); },
    jumpseat: (icao: string, notThrough = false) => take(calls.jumpseat(icao, notThrough)),
    /** `quiet`: nobody pressed for it, so a refusal is not said. */
    aircraft: (row: AircraftRow, quiet = false) => {
      if (!view) return;
      const mine = { row, problem: null };
      setProblem(null);
      setAircraft(mine);
      const over = (then: typeof aircraft) => setAircraft((now) => (now === mine ? then : now));
      calls.aircraft(row.to, row.callsign, row.departs, view.version).then((v) => { got(v); over(null); }, (e: Error) => over(quiet ? null : { row, problem: e.message }));
    },
  };
}
