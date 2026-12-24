import { useCallback, useEffect, useState, useSyncExternalStore } from 'react';
import { listCalls, getAppChoices, getWallpaper, getWallpaperThumb, postAppBrowse, postAppNotice, getDebrief, getInsights, getApproaches, getHistory, getPlugins, postHistoryRead, postBringIn, postDropHistory, postRemoveHistory, postGoals, postMute, postUnmute, getSetup, postAnswer, postCancel, postCompare, postCheckSessions, postCheckPlan, postDone, postNext, postKeepOpen, postLeave, postStopVPilot, postPlan, postSetup, postSignIn, postStart, type PlanPost, type StartRequest } from './answer.ts';
import { createSession } from './session.ts';
import type { Interruption, SessionSite } from './state.ts';
import { useCatalogue } from './useCatalogue.ts';
import { createActions } from './wire/actions.ts';

export { newest } from './session.ts';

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

  const { take } = session;
  const answer = useCallback(async (flightId: string, action: 'resume' | 'end', question: Interruption) => {
    take(await postAnswer(flightId, action, question));
  }, [take]);
  const start = useCallback(async (typed: StartRequest) => take(await postStart(typed)), [take]);
  const checkSessions = useCallback(async () => take(await postCheckSessions()), [take]);
  const checkPlan = useCallback(async () => take(await postCheckPlan()), [take]);
  const signIn = useCallback(async (site: SessionSite) => take(await postSignIn(site)), [take]);
  const keepOpen = useCallback(async (round: number) => take(await postKeepOpen(round)), [take]);
  const leave = useCallback(async (flightId: string, round: number) => take(await postLeave(flightId, round)), [take]);
  const stopVPilot = useCallback(async (flightId: string, round: number) => take(await postStopVPilot(flightId, round)), [take]);
  const done = useCallback(async (flightId: string, without?: boolean) => take(await postDone(flightId, without)), [take]);
  const flyOn = useCallback(async (flightId: string, disconnect: boolean) => take(await postNext(flightId, disconnect)), [take]);
  const cancel = useCallback(async (flightId: string) => take(await postCancel(flightId)), [take]);
  const answerApp = useCallback(async (key: string, begin: boolean) => take(await postAppNotice(key, begin)), [take]);
  const plan = useCallback(async (flightId: string, what: PlanPost) => take(await postPlan(flightId, what)), [take]);

  return {
    snapshot, lost, lock, actions, answer, start, lists: listCalls, checkSessions, checkPlan, signIn, keepOpen, leave, stopVPilot, done, flyOn, cancel, plan, debrief: getDebrief, insights: getInsights, approaches: getApproaches, saveGoals: postGoals, mute: postMute, unmute: postUnmute, compare: postCompare,
    history: getHistory, readHistory: postHistoryRead, bringIn: postBringIn, dropHistory: postDropHistory, removeHistory: postRemoveHistory, setup: getSetup, plugins: getPlugins, postSetup,
    appChoices: getAppChoices, browseApp: postAppBrowse, answerApp, wallpaper: getWallpaper, wallpaperThumb: getWallpaperThumb,
    unlock: session.unlock, lockNow: session.lockNow, input: session.input, pin: session.pin, phone: session.phone,
  };
}
