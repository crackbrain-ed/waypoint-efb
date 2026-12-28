import { useEffect, useState, useSyncExternalStore } from 'react';
import { listCalls, getWallpaper, getWallpaperThumb, getDebrief, getInsights, getAnswerPage, getAnswers, getApproaches, getFlightMoments, getFlightPage, getFlightSet, getHistory, getPlugins, postGoals, postMute, postPageFault, postSeen, postUnmute, getSetup } from './answer.ts';
import { createSession } from './session.ts';
import { useCatalogue } from './useCatalogue.ts';
import { createActions } from './wire/actions.ts';

export { newest } from './session.ts';

// One that is not told stands in the browser's console alone.
const fault = (told: Parameters<typeof postPageFault>[0]) => { postPageFault(told).catch(() => {}); };

/** The live state and the lock from the session. Every function it returns keeps its identity. */
export function useLiveState() {
  const [session] = useState(() => createSession()), [actions] = useState(() => createActions(session));
  const { snapshot, lost, lock } = useSyncExternalStore(session.subscribe, session.getState);
  useEffect(() => {
    session.start();
    return () => {
      actions.stop();
      session.stop();
    };
  }, [session, actions]);

  // Once the core has let this page in: before that a phone's lock is not known.
  useCatalogue(getPlugins, lost || !snapshot, lock.locked);

  return {
    snapshot, lost, lock, actions, lists: listCalls, debrief: getDebrief, insights: getInsights, approaches: getApproaches, flightPage: getFlightPage, moments: getFlightMoments, answerPage: getAnswerPage, answers: getAnswers, flightSet: getFlightSet, seen: postSeen, saveGoals: postGoals, mute: postMute, unmute: postUnmute,
    history: getHistory, setup: getSetup, fault, wallpaper: getWallpaper, wallpaperThumb: getWallpaperThumb,
    lockNow: session.lockNow, input: session.input, pin: session.pin, phone: session.phone,
  };
}
