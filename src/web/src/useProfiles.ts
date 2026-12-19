// The SimBrief profiles of the chosen aircraft: asked for when Fly needs them, and held per aircraft.
import { useEffect, useRef, useState } from 'react';
import type { ListCalls } from './answer.ts';
import type { ProfilesView } from './state.ts';

/** How long Dispatch waits for an answer under way: after that SimBrief's default is sent. */
const patience = 3000;

export function useProfiles(call: ListCalls['profiles'], wanted: boolean, type: string, registration: string) {
  const key = wanted ? `${type} ${registration}` : null;
  const [held, setHeld] = useState<{ key: string; view: ProfilesView | null } | null>(null);
  const asked = useRef<Promise<ProfilesView | null> | null>(null);
  useEffect(() => {
    asked.current = null;
    if (!key || !call) return;
    let over = false;
    const answer = call(type, registration).catch(() => null);
    asked.current = answer;
    void answer.then((view) => { if (!over) setHeld({ key, view }); });
    return () => { over = true; };
  }, [key]);
  const done = !call || held?.key === key;
  return {
    /** Null while it is asked for, and when there is no answer. */
    view: held && held.key === key ? held.view : null,
    reading: !!key && !done,
    settled: (): Promise<ProfilesView | null> => (done || !asked.current ? Promise.resolve(held?.view ?? null)
      : Promise.race([asked.current, new Promise<null>((ok) => { setTimeout(() => ok(null), patience); })])),
  };
}

export const DEFAULT_PROFILE = 'default';

/** The profile that is sent: the one picked here, else the saved airframe picked as the aircraft, else the one sent last time. */
export function profileOf(view: ProfilesView | null, picked: string | null, airframe: string | null): string {
  return picked ?? airframe ?? view?.remembered ?? DEFAULT_PROFILE;
}
