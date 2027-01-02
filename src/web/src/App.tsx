import { useEffect, useMemo, useRef, useState } from 'react';
import { alertToast } from './alertToast.ts';
import { reportCalls, type ListCalls, type LockState } from './answer.ts';
import { BookContext, type Book, type InsightsCalls } from './book.ts';
import { DebriefContext, type OpenDebrief } from './debriefPage.ts';
import { bookFrom, eventsFrom, tabOf, useBookAddress } from './bookAddress.ts';
import { HOP, hopNow, useBookSteps } from './bookSteps.ts';
import { titleAt } from './finger.ts';
import { FaultContext, type PageFault } from './fault.ts';
import { LockContext, type PhoneApi, type PinApi } from './lockContext.ts';
import { withoutReads } from './lost.ts';
import { pageFor, type OwnPage } from './page.ts';
import { LineApp } from './pages/LineApp.tsx';
import { Lock } from './pages/around/Lock.tsx';
import { ArrivalContext, PlacesContext, type OpenOnArrival } from './places.ts';
import type { ReportKind } from './report.ts';
import { FlowContext, type FlowView } from './flowView.ts';
import { SITE } from './oldNames.ts';
import { draftOf, neverByItself, notTaken, withRoute, type StartDraft } from './startFields.ts';
import { lookUpAirport } from './airports.ts';
import { StartContext, type EventsBetween } from './startView.ts';
import type { HistoryState, Debrief, SetupView, Snapshot } from './state.ts';
import { useOwnPictures } from './useOwnPictures.ts';
import { useInputReports } from './useInputReports.ts';
import { noDraft, ReportContext, type ReportCalls, type ReportDraft } from './useReport.ts';
import { useTools, withRole } from './tools.ts';
import { ToastContext, useToast } from './useToast.ts';
import { useLiveState } from './useLiveState.ts';
import { applyMotion, lookOf } from './look.ts';
import type { LastPlace } from './stage/values.ts';
import { scenarioFor } from './viewModel.ts';
import { listenToWindow } from './windowMessages.ts';
import type { Actions } from './wire/actions.ts';

export interface Core extends InsightsCalls {
  /** One of the pilot's own wallpapers, and its thumbnail. */
  wallpaper: (id: string) => Promise<Blob | null>;
  wallpaperThumb: (id: string) => Promise<Blob | null>;
  lists: ListCalls;
  history: () => Promise<HistoryState>;
  setup: () => Promise<SetupView>;
  report?: ReportCalls;
  /** A part of the page that can't be drawn, for wayPoint's own log. */
  fault?: (fault: PageFault) => void;
}

export interface LockCalls {
  lock: LockState;
  lockNow: () => void;
  pin: PinApi;
  phone: PhoneApi;
  /** The pilot touched, typed or scrolled: told to the core, at most every 15 s. */
  input?: () => void;
}

const noInput = () => {};

/** The page for a snapshot. Which debrief is open is all it remembers between pages. */
export function AppView({ snapshot: last, lost, lists, debrief, setup, wallpaper, wallpaperThumb, insights, approaches, flightPage, moments, answerPage, answers, flightSet, seen, saveGoals, mute, unmute, history, lock, lockNow, pin, phone, input = noInput, report = reportCalls, fault, still = false, actions, onPage }:
  Core & LockCalls & { snapshot: Snapshot | null; lost: boolean; still?: boolean; actions: Actions; onPage?: () => void }) {
  useTools();
  const lastPlace = useRef<LastPlace | null>(null);
  const snapshot = useMemo(() => (last && lost ? withoutReads(last) : last), [last, lost]);
  const [opened, setOpened] = useState<string | null>(null);
  // The place in the address.
  const [addressed] = useState(() => bookFrom(window.location.search));
  const [toEvents] = useState(() => eventsFrom(window.location.search));
  const [view, setView] = useState<OwnPage | null>(addressed ? 'logbook' : toEvents && 'events');
  // The page of the events: the flight it was opened for, the airport it says, and the one that goes back to Fly.
  const [eventsAt, setEventsAt] = useState<Pick<EventsBetween, 'flight' | 'airport'>>({ flight: null, airport: toEvents?.events ?? null }), eventsWanted = useRef<string | null>(null);
  // Where in Insights the pilot is lives here: a debrief or a lock unmounts the page.
  const steps = useBookSteps(addressed), { here } = steps;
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
      // The page before a flight has put the cursor there itself (pages/fly/useBefore.ts), and the Logbook on the press that opened a debrief.
      if (!document.activeElement?.matches('.wl-where-to__field, [role="tabpanel"] *')) document.querySelector<HTMLElement>('.wl-app-shell h1')?.focus();
      if (page !== 'start') flownOn.current = false;
    }
    shown.current = page;
  });

  // An alert is told once and on every page, as alertToast says it: the first of those new in a snapshot. What is there as the
  // page opens is not, nor what came while locked, which Windows told. Another pilot's has no title while locked: it comes again with its words.
  const { toast, show: showToast, hide: hideToast } = useToast();
  const alerted = useRef<Set<string> | null>(null), beforeLock = useRef<Set<string> | null>(null);
  useEffect(() => {
    if (lock.locked) {
      beforeLock.current = alerted.current ?? beforeLock.current ?? new Set();
      alerted.current = null;
      hideToast();
      return;
    }
    if (!snapshot) return;
    const fresh = (snapshot.flight?.alerts ?? []).map((a) => ({ ...a, key: `${snapshot.flight!.id} ${a.id}` })).filter((a) => a.title && !alerted.current?.has(a.key));
    const tell = alerted.current ? fresh[0] : beforeLock.current && fresh.find((a) => a.kind === 'pilotMessage' && !beforeLock.current!.has(a.key));
    if (tell) showToast(alertToast(tell));
    beforeLock.current = null;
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

  // Reduce movement holds for the whole document.
  const look = lookOf(snapshot);
  useEffect(() => {
    applyMotion(document.documentElement, look);
  }, [look.reduceMotion]);

  // Locked, only what the lock status told, and never an own picture; before the first snapshot, what it told last.
  const told = lock.locked ? (lock.wallpaper?.own ? undefined : lock.wallpaper) : snapshot ? snapshot.wallpaper : lock.wallpaper;
  const ownId = told?.own ? told.id : undefined;
  const ownPictures = useOwnPictures(ownId ? { [ownId]: '1' } : undefined, wallpaper);

  const book = view === 'logbook';
  // A debrief is put away by any place pressed; the Logbook opens on its own tab.
  const [then, setThen] = useState<OpenOnArrival | null>(null), [arrived, setArrived] = useState(0), section = useRef<string | null>(null);
  // Where a plugin's row, or Fly for an idea of Insights, was opened from: Back returns there, to the line whose press it was. The browser's own history has a
  // step for it, on the same address, only as long as Back has somewhere to go: a step left behind would be a dead press.
  // From Fly it may go on to a plugin's settings: `before` is the way back that waits meanwhile. After a reload on Fly the step itself says that it leads to Insights.
  interface From { to: keyof typeof HOP; view: OwnPage | null; line?: string; before?: From; loaded?: true }
  const [loaded] = useState((): From | null => (hopNow() === 'start' ? { to: 'start', view: 'logbook', loaded: true } : null)), cameFrom = useRef(loaded);
  const mark = (to: From['to']) => { if (!hopNow()) window.history.pushState(HOP[to], ''); };
  const shownNow = useRef({ book, debrief: false });
  shownNow.current = { book, debrief: book && opened !== null };
  const hop = (to: From['to'], line?: string) => {
    cameFrom.current = { to, view, line, ...(cameFrom.current && { before: cameFrom.current }) };
    // An account may be opened again while the step before is still taken off.
    steps.run(() => { if (cameFrom.current) mark(cameFrom.current.before?.to ?? cameFrom.current.to); });
  };
  const go = (next: OwnPage | null, open?: OpenOnArrival) => {
    if (next === 'settings' && open?.plugin && page !== 'settings') hop('settings', open.plugin);
    setOpened(null);
    setThen(open ?? null);
    setArrived((n) => n + 1);
    if (next === 'logbook') steps.to({ tab: 'logbook' });
    setView(next);
  };
  // Left by any other way than Back: the rail, a link, a Windows notification, a flight that takes the page.
  useEffect(() => {
    if (cameFrom.current && (cameFrom.current.to === page || (cameFrom.current.loaded && !snapshot))) return;
    cameFrom.current = null;
    if (book) steps.hopOff();
    else steps.leave();
  }, [page, book, !snapshot]);
  // After that: the address of a page that is left stays until its steps are off.
  useBookAddress(!!snapshot, useMemo(() => (book ? here : view === 'events' ? { events: eventsAt.airport } : null), [book, here, view, eventsAt.airport]), steps.landed, steps.moving);
  useEffect(() => {
    // The first Back over a debrief only closes it.
    const closed = () => { if (shownNow.current.debrief) setOpened(null); return shownNow.current.debrief; };
    const back = () => steps.land(() => {
      const from = cameFrom.current;
      if (from) {
        cameFrom.current = from.before ?? null;
        if (from.before) mark(from.before.to);
        setThen(from.line === undefined ? null : { line: from.line, back: true });
        setView(from.view);
        if (from.loaded) steps.to(bookFrom(window.location.search) ?? { tab: 'home' });
        else if (from.view === 'logbook') steps.follow(() => false);
        return;
      }
      // Forward onto a step that leads nowhere any more.
      if (hopNow()) steps.hopOff();
      else if (shownNow.current.book) steps.follow(closed);
      else steps.dead();
    });
    // wayPoint's own window leaves the browser's keys out.
    const key = (e: KeyboardEvent) => {
      if (e.key !== 'ArrowLeft' || !e.altKey || !(cameFrom.current || (shownNow.current.book && steps.depth()))) return;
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
  // "Plan it" on Insights: Fly with the two airports. Only those the directory knows are taken, and nothing of the pilot's is written over.
  const newest = useRef({ snapshot, draft, view, go, hop });
  newest.current = { snapshot, draft, view, go, hop };
  const plan = (from: string, to: string) => {
    // A booking that is open at the airline stands on Fly. The core tells it from what it has read already.
    const { snapshot: s } = newest.current, booked = s?.lists && s.setup.airline === 'saved' && s.setup.bookForMe ? lists.view().then((v) => !!v.open) : false;
    const fill = (known: boolean, booked: boolean, why: 'unknown' | 'unanswered') => {
      const now = newest.current, setup = now.snapshot?.setup;
      // The pilot has gone on meanwhile, or a flight has begun.
      if (!setup || now.view !== 'logbook' || pageFor(now.snapshot, null) !== 'start') return;
      const planner = setup[SITE.planner] === 'saved', off = !!now.snapshot!.needs?.[scenarioFor('planned', false)]?.includes(withRole('planner'));
      const held = neverByItself(now.draft ?? draftOf(now.snapshot!.offer), setup.featured, { airline: setup.airline === 'saved', planned: planner });
      const next = known ? withRoute(held, setup, { from, to }, planner && !off, booked) : null;
      if (next) setDraft(next);
      else showToast(notTaken(from, to, known ? 'held' : why));
      now.hop('start');
      now.go(null);
    };
    Promise.all([booked, ...[from, to].map(async (code) => (/^[A-Z0-9]{4}$/.test(code) ? lookUpAirport(code) : null))] as const).then(([open, ...found]) => fill(found.every(Boolean), open, 'unknown'), () => fill(false, false, 'unanswered'));
  };
  // A Windows notification pressed: the flight at its ask, or the debrief. The setters never change, so once is enough.
  useEffect(() => listenToWindow((told) => {
    setView(null);
    setThen(null);
    setOpened(told.open === 'debrief' ? told.id : null);
  }), []);

  const insightsCalls = { insights, approaches, flightPage, moments, debrief, answerPage, answers, flightSet, seen, saveGoals, mute, unmute };
  const newBook: Book = {
    ...insightsCalls, history, sub: here.sub, onSub: steps.to, down: steps.down, beside: steps.beside, up: steps.up, from: here.from ?? tabOf(here.sub), depth: here.depth, kept: steps.kept, open: setOpened, start: () => go(null), plan: pageFor(snapshot, null) === 'start' ? plan : null, network: () => go('settings', { plugin: withRole('network') }),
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
  return (
    <LockContext.Provider value={{ pinSet: lock.pinSet, lockNow, pin, phone, here: __TABLET__ ? 'device' : lock.here ?? 'pc' }}>
      <PlacesContext.Provider value={(to, open) => { if (snapshot) go(to, open); }}>
        <ToastContext.Provider value={showToast}>
          <ReportContext.Provider value={reports}>
            <ArrivalContext.Provider value={{ opening: then, arrived, onOpened: () => setThen(null), section }}>
              {lock.locked ? <Lock lock={lock} actions={actions} /> : (
                <FaultContext.Provider value={fault ?? null}><DebriefContext.Provider value={openDebrief}><BookContext.Provider value={newBook}><FlowContext.Provider value={flow}><StartContext.Provider value={{ draft: looked, change, reads: lists, flownOn, events: between }}>
                  <LineApp onPage={onPage} over={over} setupVersion={async () => (await setup()).version} told={snapshot} lost={lost} lock={lock} page={page} fromLogbook={book} go={(to) => { if (snapshot) go(to); }} actions={actions} still={still || look.reduceMotion} last={lastPlace} pictures={{ ownUrl: ownId ? ownPictures[ownId] : undefined, thumb: wallpaperThumb }} />
                </StartContext.Provider></FlowContext.Provider></BookContext.Provider></DebriefContext.Provider></FaultContext.Provider>
              )}
            </ArrivalContext.Provider>
          </ReportContext.Provider>
        </ToastContext.Provider>
      </PlacesContext.Provider>
    </LockContext.Provider>
  );
}

/** `onDrawn` is called once, when the page has drawn what the core told first. */
export function App({ onDrawn, still }: { onDrawn?: () => void; still?: boolean }) {
  const live = useLiveState();
  const [paged, setPaged] = useState(false), drawn = live.lock.locked || (live.snapshot !== null && paged);
  useEffect(() => { if (drawn) onDrawn?.(); }, [drawn, onDrawn]);
  return <AppView {...live} still={still} onPage={() => setPaged(true)} />;
}
