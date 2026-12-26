import { useEffect, useMemo, useRef, useState } from 'react';
import { reportCalls, type CoreError, type ListCalls, type LockState, type PlanPost, type StartRequest } from './answer.ts';
import { BookContext, type Book } from './book.ts';
import { DebriefContext, type OpenDebrief } from './debriefPage.ts';
import { bookFrom, eventsFrom, useBookAddress } from './bookAddress.ts';
import type { AppCalls } from './components/AddApp.tsx';
import { FlowsPage } from './components/FlowsPage.tsx';
import { FirstRun, type SetupCalls } from './components/FirstRun.tsx';
import { LockContext, type PhoneApi, type PinApi } from './components/LockButton.tsx';
import { LockScreen } from './components/LockScreen.tsx';
import { OnThePc } from './components/OnThePc.tsx';
import { ReportSheet } from './components/ReportSheet.tsx';
import { Settings } from './components/Settings.tsx';
import { ArrivalContext, PlacesContext, type OpenOnArrival, type OwnPage } from './components/NavRail.tsx';
import { DebriefScreen } from './components/DebriefScreen.tsx';
import { InsightsPages, type InsightsCalls } from './components/InsightsPages.tsx';
import type { HistoryCalls } from './useHistory.ts';
import type { Sub } from './components/InsightsShell.tsx';
import { FlightScreen, type Answer } from './components/FlightScreen.tsx';
import { StartScreen } from './components/StartScreen.tsx';
import { Toast } from './components/Toast.tsx';
import { Wallpaper, WallpaperContext } from './components/Wallpaper.tsx';
import { titleAt } from './finger.ts';
import { withoutReads } from './lost.ts';
import type { Look } from './lookSwitch.ts';
import { pageFor } from './page.ts';
import { LineApp } from './pages/LineApp.tsx';
import { Lock } from './pages/around/Lock.tsx';
import type { ReportKind } from './report.ts';
import { FlowContext, type FlowView } from './flowView.ts';
import { draftOf, type StartDraft } from './startFields.ts';
import { StartContext, type EventsBetween } from './startView.ts';
import type { Debrief, PluginCatalogue, SessionSite, Snapshot } from './state.ts';
import { AppAnswersContext, ClosingContext } from './useClosing.ts';
import { useOwnPictures } from './useOwnPictures.ts';
import { useInputReports } from './useInputReports.ts';
import { noDraft, ReportContext, type ReportCalls, type ReportDraft } from './useReport.ts';
import { useTools, withRole } from './tools.ts';
import { ToastContext, useToast } from './useToast.ts';
import { aircraftFor } from './wallpaperAircraft.ts';
import { useLiveState } from './useLiveState.ts';
import { applyRoot, lookOf, rootAttributes } from './look.ts';
import type { LastPlace } from './stage/values.ts';
import { listenToWindow } from './windowMessages.ts';
import type { Actions } from './wire/actions.ts';

export interface Core extends InsightsCalls, AppCalls, HistoryCalls {
  /** The answer to the notice about one of the pilot's apps. */
  answerApp: (key: string, start: boolean) => Promise<void>;
  /** One of the pilot's own wallpapers, and its thumbnail. */
  wallpaper: (id: string) => Promise<Blob | null>;
  wallpaperThumb: (id: string) => Promise<Blob | null>;
  answer: Answer;
  /** Fetches the real flight's track for a debrief, once, on the pilot's press. */
  compare?: (flightId: string) => Promise<unknown>;
  start: (typed: StartRequest) => Promise<void>;
  /** A look, in the background, whether the pilot is signed in. */
  checkSessions: () => Promise<void>;
  checkPlan: () => Promise<void>;
  lists: ListCalls;
  /** Shows the site's page to sign in on. */
  signIn: (site: SessionSite) => Promise<void>;
  /** `without`: "Finish without it", with the Pegasus report not seen as sent. */
  done: (flightId: string, without?: boolean) => Promise<void>;
  /** "Fly on from here": Done, and with `disconnect` (the page said so) off VATSIM. */
  flyOn: (flightId: string, disconnect: boolean) => Promise<void>;
  cancel: (flightId: string) => Promise<void>;
  /** "Keep them open", for the countdown that was shown. */
  keepOpen: (round: number) => Promise<void>;
  /** "Leave it to me", for the countdown to a press in Pegasus. */
  leave: (flightId: string, round: number) => Promise<void>;
  /** "Stop", for the countdown to connecting or disconnecting vPilot. */
  stopVPilot: (flightId: string, round: number) => Promise<void>;
  debrief: (flightId: string) => Promise<Debrief>;
  plan: (flightId: string, what: PlanPost) => Promise<void>;
  setup: SetupCalls['setup'];
  /** The plugins, how each stands and what is set. */
  plugins: () => Promise<PluginCatalogue>;
  postSetup: SetupCalls['postSetup'];
  report?: ReportCalls;
}

export interface LockCalls {
  lock: LockState;
  unlock: (pin: string) => Promise<void>;
  lockNow: () => void;
  pin: PinApi;
  phone: PhoneApi;
  /** The pilot touched, typed or scrolled: told to the core, at most every 15 s. */
  input?: () => void;
}

const noInput = () => {};
/** The mark of wayPoint's own step in the browser's history. */
const HOP = 'waypoint-plugin';

/** The page for a snapshot. Which debrief is open is all it remembers between pages. */
export function AppView({ snapshot: last, lost, answer, start, lists, checkSessions, checkPlan, signIn, keepOpen, leave, stopVPilot, done, flyOn, cancel, debrief, plan, setup, plugins, postSetup, appChoices, browseApp, answerApp, wallpaper, wallpaperThumb, insights, approaches, saveGoals, mute, unmute, compare, history, readHistory, bringIn, dropHistory, removeHistory, lock, unlock, lockNow, pin, phone, input = noInput, report = reportCalls, line: wanted = null, actions, onPage }:
  Core & LockCalls & { snapshot: Snapshot | null; lost: boolean; line?: Look | null; actions?: Actions; onPage?: () => void }) {
  useTools();
  // The new pages, unless the address asks for the old ones. The lock comes first there too, as it is today.
  const line = wanted && actions && !lock.locked ? { ...wanted, actions } : null;
  // Its lock has no picture behind it: nothing of today's look is drawn with it.
  const newLock = !!wanted && !!actions && lock.locked;
  const lastPlace = useRef<LastPlace | null>(null);
  const snapshot = useMemo(() => (last && lost ? withoutReads(last) : last), [last, lost]);
  const [opened, setOpened] = useState<string | null>(null);
  // Only the new pages have a place in the address.
  const [addressed] = useState(() => (wanted ? bookFrom(window.location.search) : null));
  const [toEvents] = useState(() => (wanted ? eventsFrom(window.location.search) : null));
  const [view, setView] = useState<OwnPage | null>(addressed ? 'logbook' : toEvents && 'events');
  // The page of the events: the flight it was opened for, the airport it says, and the one that goes back to Fly.
  const [eventsAt, setEventsAt] = useState<Pick<EventsBetween, 'flight' | 'airport'>>({ flight: null, airport: toEvents?.events ?? null }), eventsWanted = useRef<string | null>(null);
  // Where in Insights the pilot is lives here: a debrief or a lock unmounts the page.
  const [sub, setSub] = useState<Sub>(addressed ?? { tab: 'logbook' });
  // What was typed on Start lives here, above the lock: it is in memory only and never sent.
  // Null until something is touched: the card then shows what the offer says, such as what a cancel kept.
  const [draft, setDraft] = useState<StartDraft | null>(null);
  // The report that is open, over any page, and what was typed for each kind: closing the sheet loses nothing, Done does.
  const [reporting, setReporting] = useState<{ kind: ReportKind; last: boolean } | null>(null);
  const drafts = useRef<Record<ReportKind, ReportDraft>>({ problem: noDraft, idea: noDraft });
  const reports = useMemo(() => ({ open: (kind: ReportKind, last = false) => setReporting({ kind, last: last || drafts.current[kind].last }), crashSeen: report.crashSeen }), [report]);
  useInputReports(lock.pinSet && !lock.locked, input);
  // A flight finished before a restart, with its report open: its debrief opens with the question, once.
  const reopens = !lock.locked && snapshot?.flight?.report?.afterRestart ? snapshot.flight.id : null;
  const [reopened, setReopened] = useState<string | null>(null);
  if (reopens && reopens !== reopened) {
    setReopened(reopens);
    setOpened(reopens);
  }
  const page = pageFor(snapshot, opened, view);
  const under = pageFor(snapshot, opened);
  // A flight that takes the page puts an open debrief away: it does not come back later.
  if (snapshot && opened && page === 'flight') setOpened(null);
  // A flight (or first run) that takes the place under the pages puts the draft away: what was typed was for it. Flows,
  // Settings, a debrief and a lock keep it. `under`, not `page`: a flight begun elsewhere while Flows shows counts too.
  // Only as it takes over: the switches on Flows still choose a flow to read while a flight is open.
  const taken = under === 'flight' || under === 'firstRun';
  const [wasTaken, setWasTaken] = useState(false);
  if (!lock.locked && snapshot && taken !== wasTaken) {
    setWasTaken(taken);
    if (taken && draft !== null) setDraft(null);
    if (taken) setEventsAt((now) => ({ ...now, flight: null }));
  }

  // "Fly on from here" was pressed: Fly opens with the cursor in To.
  const flownOn = useRef(false);
  const shown = useRef<string | null>(null);
  useEffect(() => {
    // While locked the page has a value of its own, so the heading takes the focus after an unlock.
    if (lock.locked) { shown.current = 'locked'; return; }
    if (!snapshot) return;
    if (shown.current && shown.current !== page) {
      const to = flownOn.current && page === 'start' ? document.getElementById('fly-to') : null;
      // The page before a flight of the new look has put the cursor there itself (pages/fly/useBefore.ts).
      if (!document.activeElement?.matches('.wl-where-to__field')) (to ?? document.querySelector<HTMLElement>('.wp-app main h1, .wp-wizard main h1, .wl-app-shell h1'))?.focus();
      if (to || !line || page !== 'start') flownOn.current = false;
    }
    shown.current = page;
  });

  // An alert is told once and on every page, by its title: the first of those new in a snapshot. What is there as the
  // page opens is not, nor what came while locked: the Windows notification told that.
  const { toast, show: showToast, hide: hideToast } = useToast(!line);
  const alerted = useRef<Set<string> | null>(null);
  useEffect(() => {
    if (lock.locked) {
      alerted.current = null;
      hideToast();
      return;
    }
    if (!snapshot) return;
    const fresh = (snapshot.flight?.alerts ?? []).map((a) => ({ ...a, key: `${snapshot.flight!.id} ${a.id}` })).filter((a) => !alerted.current?.has(a.key));
    if (alerted.current && fresh[0]) showToast({ title: fresh[0].title, body: '', icon: 'bell' });
    alerted.current ??= new Set();
    for (const a of fresh) alerted.current.add(a.key);
  }, [snapshot, lock.locked]);

  // In the tablet nothing rests on a thing to read its title: a press tells it. Before the press opens another place.
  if (__TABLET__) {
    useEffect(() => {
      const press = (e: Event) => {
        const words = !e.defaultPrevented && titleAt(e.target as Element); // The end of a drag is no press.
        if (words) showToast({ title: words, body: '' });
      };
      document.addEventListener('click', press, true);
      return () => document.removeEventListener('click', press, true);
    }, []);
  }

  // Show tips, Reduce movement and panel solidity apply to the whole document; panels are solid without a picture.
  const look = lookOf(snapshot);
  const wallpaperDrawn = Boolean(snapshot?.wallpaper) && !line && !newLock;
  useEffect(() => {
    applyRoot(document.documentElement, rootAttributes(look, wallpaperDrawn));
  }, [look.panelOpacity, look.showTips, look.reduceMotion, wallpaperDrawn]);

  // A refused "Keep them open", until the next press, another page, or the end of its countdown and the closing.
  const [refusal, setRefusal] = useState<{ page: string; round: number; words: string } | null>(null);
  const on = lock.locked ? 'locked' : page;
  const running = snapshot?.closing;
  const asked = running && (running.state === 'countdown' || running.state === 'held' || running.state === 'closing');
  if (refusal && (refusal.page !== on || !asked || running.round !== refusal.round)) setRefusal(null);
  // The round whose Keep has no answer yet, and the number of the newest press: only its answer is told.
  const sending = useRef<number | null>(null);
  const presses = useRef(0);
  // A refused "Leave it to me". It is refused because its countdown is over, so it outlives it: until the next press,
  // another page, another flight or another countdown.
  const [left, setLeft] = useState<{ page: string; flightId: string; countdown: string; words: string } | null>(null);
  const counting = snapshot?.pegasus;
  if (left && (left.page !== on || (snapshot && snapshot.flight?.id !== left.flightId)
    || (counting && `${counting.step} ${counting.round}` !== left.countdown))) setLeft(null);
  const leaving = useRef<string | null>(null);
  const leaves = useRef(0);
  const leaveIt = (flightId: string, round: number) => {
    const key = `${flightId} ${round}`;
    if (leaving.current === key) return;
    leaving.current = key;
    const press = ++leaves.current;
    const countdown = `${counting?.step} ${round}`;
    setLeft(null);
    leave(flightId, round)
      .catch((e: CoreError) => {
        if (press === leaves.current && e.code !== 'locked') setLeft({ page: on, flightId, countdown, words: e.message });
      })
      .finally(() => { if (press === leaves.current) leaving.current = null; });
  };
  // A refused Stop, until the next press, another page or another flight. One press for one countdown.
  const [stopped, setStopped] = useState<{ page: string; flightId: string; round: number; words: string } | null>(null);
  const countdown = snapshot?.flight?.asks?.find((a) => a.countdown)?.countdown;
  if (stopped && (stopped.page !== on || (snapshot && snapshot.flight?.id !== stopped.flightId)
    || (countdown && countdown.round !== stopped.round))) setStopped(null);
  const stopping = useRef<string | null>(null);
  const stopIt = (flightId: string, round: number) => {
    const key = `${flightId} ${round}`;
    if (stopping.current === key) return;
    stopping.current = key;
    setStopped(null);
    stopVPilot(flightId, round)
      .catch((e: CoreError) => { if (e.code !== 'locked') setStopped({ page: on, flightId, round, words: e.message }); })
      .finally(() => { if (stopping.current === key) stopping.current = null; });
  };
  const closing = {
    keep: (round: number) => {
      // A second press would be refused, and said so, after one that worked.
      if (sending.current === round) return;
      sending.current = round;
      const press = ++presses.current;
      setRefusal(null);
      keepOpen(round)
        .catch((e: CoreError) => {
          if (press === presses.current && e.code !== 'locked') setRefusal({ page: on, round, words: e.message });
        })
        .finally(() => { if (press === presses.current) sending.current = null; });
    },
    refused: refusal?.page === on ? refusal.words : null,
    leave: leaveIt,
    leaveRefused: left?.page === on ? left.words : null,
    stop: stopIt,
    stopRefused: stopped?.page === on ? stopped.words : null,
  };

  // A refused answer to an app's notice, until the next press, another page or another notice.
  const [appRefusal, setAppRefusal] = useState<{ page: string; key: string; words: string } | null>(null);
  if (appRefusal && (appRefusal.page !== on || (snapshot && snapshot.appNotices?.[0]?.key !== appRefusal.key))) setAppRefusal(null);
  // The notice whose answer is on its way: a second press would be refused after one that worked.
  const answering = useRef<string | null>(null);
  const appAnswers = {
    answer: (key: string, begin: boolean) => {
      if (answering.current === key) return;
      answering.current = key;
      setAppRefusal(null);
      answerApp(key, begin)
        .catch((e: CoreError) => { if (e.code !== 'locked') setAppRefusal({ page: on, key, words: e.message }); })
        .finally(() => { if (answering.current === key) answering.current = null; });
    },
    refused: appRefusal?.page === on ? appRefusal : null,
  };
  // Locked, only what the lock status told, and never an own picture; before the first snapshot, what it told last.
  const told = lock.locked ? (lock.wallpaper?.own ? undefined : lock.wallpaper) : snapshot ? snapshot.wallpaper : lock.wallpaper;
  // The strength under the slider. It replaces only the strength, so it can't bring a picture back in flight.
  const [preview, setPreview] = useState<number | null>(null);
  const picture = told && preview !== null ? { ...told, strength: preview } : told;
  const ownId = told?.own ? told.id : undefined;
  const ownPictures = useOwnPictures(ownId ? { [ownId]: '1' } : undefined, wallpaper);

  const calls = { setup, postSetup };
  const appCalls = { appChoices, browseApp };
  const historyCalls = { history, readHistory, bringIn, dropHistory, removeHistory };
  const book = view === 'logbook';
  useBookAddress(!!line && !!snapshot, useMemo(() => (book ? sub : view === 'events' ? { events: eventsAt.airport } : null), [book, sub, view, eventsAt.airport]));
  // A debrief is put away by any place pressed; the Logbook opens on its own tab.
  const [then, setThen] = useState<OpenOnArrival | null>(null), [arrived, setArrived] = useState(0);
  // Where a plugin's row was opened from: Back returns there, to the line whose press it was. The browser's own history has a
  // step for it, on the same address, only as long as Back has somewhere to go: a step left behind would be a dead press.
  const cameFrom = useRef<{ view: OwnPage | null; line: string } | null>(null);
  // The browser takes a step off a little later, and tells it as it tells the pilot's Back.
  const takingOff = useRef(false);
  const takeOff = () => {
    if (window.history.state !== HOP || takingOff.current) return;
    takingOff.current = true;
    window.history.back();
  };
  const go = (next: OwnPage | null, open?: OpenOnArrival) => {
    if (next === 'settings' && open?.plugin && page !== 'settings') {
      cameFrom.current = { view, line: open.plugin };
      if (!takingOff.current && window.history.state !== HOP) window.history.pushState(HOP, '');
    }
    setOpened(null);
    setThen(open ?? null);
    setArrived((n) => n + 1);
    if (next === 'logbook') setSub({ tab: 'logbook' });
    setView(next);
  };
  // Left by any other way than Back: the rail, a link, a Windows notification, a flight that takes the page.
  useEffect(() => {
    if (page === 'settings') return;
    cameFrom.current = null;
    takeOff();
  }, [page]);
  useEffect(() => {
    const back = () => {
      if (takingOff.current) {
        takingOff.current = false;
        // An account was opened again meanwhile.
        if (cameFrom.current) window.history.pushState(HOP, '');
        return;
      }
      const from = cameFrom.current;
      // Forward onto a step that leads nowhere any more.
      if (!from) return takeOff();
      cameFrom.current = null;
      setThen({ line: from.line, back: true });
      setView(from.view);
    };
    // wayPoint's own window leaves the browser's keys out.
    const key = (e: KeyboardEvent) => {
      if (e.key !== 'ArrowLeft' || !e.altKey || !cameFrom.current) return;
      e.preventDefault();
      window.history.back();
    };
    window.addEventListener('popstate', back);
    window.addEventListener('keydown', key);
    return () => {
      window.removeEventListener('popstate', back);
      window.removeEventListener('keydown', key);
    };
  }, []);
  const change = (next: (now: StartDraft) => StartDraft) => setDraft((now) => next(now ?? draftOf(snapshot?.offer)));
  // A Windows notification pressed: the flight at its ask, or the debrief. The setters never change, so once is enough.
  useEffect(() => listenToWindow((told) => {
    setView(null);
    setThen(null);
    setOpened(told.open === 'debrief' ? told.id : null);
  }), []);

  const insightsCalls = { insights, approaches, saveGoals, mute, unmute };
  const logbook = (calls: Partial<InsightsCalls>) => (snapshot
    ? <InsightsPages snapshot={snapshot} lost={lost} sub={sub} onSub={setSub} onOpen={setOpened} onStart={() => go(null)} {...insightsCalls} {...calls} {...historyCalls} /> : null);
  const newBook: Book = {
    ...insightsCalls, history, sub, onSub: setSub, open: setOpened, start: () => go(null), network: () => go('settings', { plugin: withRole('network') }), today: logbook,
  };
  const between: EventsBetween = {
    ...eventsAt, wanted: eventsWanted, back: () => go(null),
    open: (flight, airport = null) => { setEventsAt({ flight, airport }); go('events'); },
    show: (airport) => setEventsAt((now) => ({ ...now, airport })),
    fly: (airport) => { eventsWanted.current = airport; go(null); },
  };
  const flyNext = () => {
    flownOn.current = true;
    setDraft(null);
    go(null);
  };
  const openDebrief: OpenDebrief = { id: opened, load: debrief, close: () => setOpened(null), flyOn: flyNext };
  const shownPage = () => {
    // The events have a page of their own only in the new look: where it can't be shown, today's page of the same place stands.
    const page = pageFor(snapshot, opened, view === 'events' ? null : view);
    // After all the hooks: an early return above them would crash React at the first lock.
    if (lock.locked) return newLock ? <Lock lock={lock} actions={actions!} /> : <LockScreen lock={lock} unlock={unlock} />;
    if (snapshot && page === 'settings') {
      return <Settings snapshot={snapshot} lost={lost} wallpaperThumb={wallpaperThumb} {...calls} plugins={plugins} lists={lists} signIn={signIn}
        opening={then} onOpened={() => setThen(null)} />;
    }
    if (snapshot && page === 'flows') {
      return <FlowsPage snapshot={snapshot} lost={lost} {...calls} {...appCalls} checkSessions={checkSessions}
        draft={draft ?? draftOf(snapshot.offer)} change={change} opening={then} onOpened={() => setThen(null)} />;
    }
    if (snapshot && page === 'logbook') {
      return logbook({});
    }
    if (snapshot && page === 'firstRun') return <FirstRun {...calls} {...appCalls} {...historyCalls} />;
    if (snapshot && page === 'start') {
      return <StartScreen snapshot={snapshot} lost={lost} start={start} signIn={signIn} checkSessions={checkSessions} checkPlan={checkPlan} lists={lists} {...calls}
        plan={plan} onOpen={setOpened} draft={draft ?? draftOf(snapshot.offer)} change={change} />;
    }
    if (snapshot && page === 'debrief') {
      return <DebriefScreen id={opened!} snapshot={snapshot} lost={lost} load={debrief} done={done} plan={plan} mute={mute} compare={compare} onClose={() => setOpened(null)} book={book}
        flyOn={flyOn} onNext={flyNext} />;
    }
    return <FlightScreen snapshot={snapshot} lost={lost} answer={answer} cancel={cancel} onDebrief={setOpened} plan={plan}
      onFigures={async (on) => { await postSetup((await setup()).version, 'briefing', { on }); }} />;
  };
  const looked = draft ?? draftOf(snapshot?.offer), flow: FlowView = {
    scenario: looked.picked ?? looked.scenario ?? snapshot?.setup.featured as FlowView['scenario'] | null | undefined ?? 'justFly', online: looked.online,
    pick: (picked, online) => change((now) => ({ ...now, picked, online })),
  };
  const closeReport = (done: boolean) => {
    if (done && reporting) drafts.current[reporting.kind] = noDraft;
    setReporting(null);
  };
  const keepReport = (now: ReportDraft) => { if (reporting) drafts.current[reporting.kind] = { ...now, last: reporting.last }; };
  const over = { message: toast, onMessageGone: hideToast, report: reporting && { ...reporting, draft: drafts.current[reporting.kind] }, onReportKeep: keepReport, onReportClose: closeReport };
  const drawnPage = () => (line ? (
    <DebriefContext.Provider value={openDebrief}><BookContext.Provider value={newBook}><FlowContext.Provider value={flow}><StartContext.Provider value={{ draft: looked, change, reads: lists, flownOn, events: between }}><LineApp onPage={onPage} over={over} setupVersion={async () => (await setup()).version} told={snapshot} lost={lost} lock={lock} page={page} fromLogbook={book} go={(to) => { if (snapshot) go(to); }} actions={line.actions} still={line.still || look.reduceMotion} last={lastPlace} pictures={{ ownUrl: ownId ? ownPictures[ownId] : undefined, thumb: wallpaperThumb }}>{shownPage()}</LineApp></StartContext.Provider></FlowContext.Provider></BookContext.Provider></DebriefContext.Provider>
  ) : shownPage());
  // The tablet is another screen of this PC. What a phone leaves to the PC, it leaves too.
  return (
    <LockContext.Provider value={{ pinSet: lock.pinSet, lockNow, pin, phone, here: __TABLET__ ? 'device' : lock.here ?? 'pc' }}>
      <ClosingContext.Provider value={closing}>
        <AppAnswersContext.Provider value={appAnswers}>
          <PlacesContext.Provider value={(to, open) => { if (snapshot) go(to, open); }}>
            <ToastContext.Provider value={showToast}>
              <ReportContext.Provider value={reports}>
                <ArrivalContext.Provider value={{ opening: then, arrived, onOpened: () => setThen(null) }}>
                  <WallpaperContext.Provider value={{ preview, setPreview }}>{drawnPage()}</WallpaperContext.Provider>
                </ArrivalContext.Provider>
              </ReportContext.Provider>
              {/* After the page: the styles find it as the page's next sibling. */}
              {!line && !newLock && <Wallpaper shown={picture} ownUrl={ownId ? ownPictures[ownId] : undefined} aircraft={aircraftFor(picture, snapshot, lock.locked)} />}
              {!line && !lock.locked && <Toast toast={toast} onDismiss={hideToast} />}
              {line ? null : __TABLET__ ? !lock.locked && <OnThePc reporting={reporting?.kind ?? null} onClose={() => setReporting(null)} /> : !lock.locked && reporting && (
                <ReportSheet {...reporting} draft={drafts.current[reporting.kind]} onKeep={keepReport} load={report.facts}
                  snapshot={snapshot} lost={lost} onClose={closeReport} />
              )}
            </ToastContext.Provider>
          </PlacesContext.Provider>
        </AppAnswersContext.Provider>
      </ClosingContext.Provider>
    </LockContext.Provider>
  );
}

/** `onDrawn` is called once, when the page has drawn what the core told first: a snapshot, or that it is locked. Of the new pages the code comes by itself, and the frame alone is no page yet. `line`: the new pages, null the old ones. */
export function App({ onDrawn, line }: { onDrawn?: () => void; line?: Look | null }) {
  const live = useLiveState();
  const [paged, setPaged] = useState(false), drawn = live.lock.locked || (live.snapshot !== null && (!line || paged));
  useEffect(() => { if (drawn) onDrawn?.(); }, [drawn, onDrawn]);
  return <AppView {...live} line={line} onPage={() => setPaged(true)} />;
}
