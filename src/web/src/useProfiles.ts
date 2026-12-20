// The SimBrief profiles of the chosen aircraft: asked for when Fly needs them, and held per aircraft.
import { useEffect, useRef, useState } from 'react';
import type { ListCalls } from './answer.ts';
import type { ProfilesView } from './state.ts';
import { limitOf, tooEarly, type Wait } from './wait.ts';

/** How long Dispatch waits for an answer under way: after that SimBrief's default is sent. */
const patience = 3000;

export function useProfiles({ profiles: call, readProfiles }: ListCalls, wanted: boolean, type: string, registration: string) {
  const key = wanted ? `${type} ${registration}` : null;
  const [held, setHeld] = useState<{ key: string; view: ProfilesView | null } | null>(null);
  const asked = useRef<Promise<ProfilesView | null> | null>(null);
  // The press that reads SimBrief's list again: while it runs, and what came of it when nothing was read.
  const [again, setAgain] = useState<{ key: string; reads: boolean; problem?: string; wait?: Wait | null } | null>(null);
  const [limited, setLimited] = useState<Wait | null>(null);
  useEffect(() => {
    asked.current = null;
    if (!key || !call) return;
    let over = false;
    const answer = call(type, registration).catch(() => null);
    asked.current = answer;
    void answer.then((view) => { if (!over) { setHeld({ key, view }); setLimited(limitOf(view)); } });
    return () => { over = true; };
  }, [key]);
  const done = !call || held?.key === key;
  const mine = again?.key === key ? again : null;
  return {
    /** Null while it is asked for, and when there is no answer. */
    view: held && held.key === key ? held.view : null,
    reading: !!key && !done,
    rereading: !!mine?.reads, problem: mine?.problem ?? null, waits: [mine?.wait, limited] as const,
    again: readProfiles && key && !mine?.reads ? () => {
      setAgain({ key, reads: true });
      readProfiles(type, registration).then((view) => {
        setHeld((now) => (now?.key === key ? { key, view } : now));
        setLimited(null);
        setAgain(null);
      }, (e: Error) => {
        const wait = tooEarly(e);
        setAgain({ key, reads: false, wait, problem: wait ? undefined : e.message });
      });
    } : null,
    settled: (): Promise<ProfilesView | null> => (done || !asked.current ? Promise.resolve(held?.view ?? null)
      : Promise.race([asked.current, new Promise<null>((ok) => { setTimeout(() => ok(null), patience); })])),
  };
}

export const DEFAULT_PROFILE = 'default';

/** The profile that is sent: the one picked here, else the saved airframe picked as the aircraft, else the one sent last time. */
export function profileOf(view: ProfilesView | null, picked: string | null, airframe: string | null): string {
  return picked ?? airframe ?? view?.remembered ?? DEFAULT_PROFILE;
}
