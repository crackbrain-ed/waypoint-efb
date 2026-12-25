import { Children, useContext, useEffect, useLayoutEffect, useRef, useState, type ReactNode } from 'react';
import { flightScreen, simAsk } from '../flightScreen.ts';
import type { CoreError, PlanPost } from '../answer.ts';
import { NOT_NOW } from '../onThePc.ts';
import { askQueue, type AskItem } from '../asks.ts';
import type { AskId, Interruption, PlanAsk, Snapshot } from '../state.ts';
import { useCountdown, usePageBanners } from '../useClosing.ts';
import { PopupsContext, usePopups } from '../usePopups.ts';
import { formatTime, hasPlan, networkOf } from '../viewModel.ts';
import { AtcCard } from './AtcCard.tsx';
import { awayBar } from '../away.ts';
import { askPlace, awayPlace } from '../askPlace.ts';
import { briefBox } from '../brief.ts';
import { flightPage, ticketWeather } from '../flightPage.ts';
import { openLeg } from '../openLeg.ts';
import { passShown } from '../flyModel.ts';
import { atcBox } from '../openLeg.ts';
import { awayAskProps, simAskProps } from '../otherAsks.ts';
import { ticketShown, ticketView } from '../ticket.ts';
import { AskCard, AskSaid, PlanAskCard } from './AskCard.tsx';
import { AskList, MoreAsks } from './AskQueue.tsx';
import { BoardingPass, Ticket, useTear } from './BoardingPass.tsx';
import { FlightBand } from './FlightBand.tsx';
import { MoreMenu } from './HeaderMenus.tsx';
import { BriefBox } from './BriefBox.tsx';
import { AlsoBox, AtcBox, RouteBox } from './LegBoxes.tsx';
import { SectorCard, WeatherCard } from './WeatherCard.tsx';
import { SILENT } from '../lost.ts';
import { readingWords } from '../reading.ts';
import { tooEarly, useWait, type Wait } from '../wait.ts';
import { PrepareSection } from './PrepareSections.tsx';
import { StartingRun } from './StartingRun.tsx';
import { runShown } from '../startRun.ts';
import { PlacesContext } from './NavRail.tsx';
import { CancelDialog, EndNowDialog } from './CancelDialog.tsx';
import { Banner } from './Banner.tsx';
import { Header } from './Header.tsx';
import { NavRail } from './NavRail.tsx';
import { EndConfirm, RecoveryDialog } from './RecoveryDialog.tsx';
import { RecordSheet } from './RecordSheet.tsx';
import { lastPosition } from '../recoveryWords.ts';
import { ResumeBoard } from './ResumeBoard.tsx';
import type { ToastText } from './Toast.tsx';
import { ToastContext } from '../useToast.ts';
import { ToolsSheet } from './ToolsSheet.tsx';
import { withRole } from '../tools.ts';

/** What is told of an ask wayPoint saw closed. The two Prepare ones are silent unless the flight is open: they close with it. */
function closedToast(ask: PlanAsk, flight: NonNullable<Snapshot['flight']>): ToastText | null {
  if (!ask.fact) return null;
  const told = flight.status === 'open';
  switch (ask.id) {
    case 'submitFiling': {
      const matches = flight.checks?.some((c) => c.id === 'filing' && c.state === 'matches');
      return !told ? null : { title: ask.fact, body: matches ? 'Same airports, alternate, level, aircraft and route as the plan.' : '', icon: 'eye' };
    }
    case 'connect':
      return !told ? null : { title: ask.fact, body: '', icon: 'eye' };
    default:
      return { title: ask.title, body: ask.fact, icon: 'eye' };
  }
}

/** The boxes under the band, as many columns as there are boxes. */
function Boxes({ children }: { children: ReactNode }) {
  const boxes = Children.toArray(children);
  return boxes.length > 0 && <div className="ol-rest" data-n={boxes.length}>{boxes}</div>;
}

export type Answer = (flightId: string, action: 'resume' | 'end', question: Interruption) => Promise<void>;

export function FlightScreen({ snapshot, lost, answer, cancel, onDebrief, plan, onFigures }: {
  snapshot: Snapshot | null; lost: boolean; answer: Answer; cancel: (flightId: string) => Promise<void>; onDebrief: (flightId: string) => void;
  plan: (flightId: string, what: PlanPost) => Promise<void>;
  /** The briefs as figures or as lines. */
  onFigures: (figures: boolean) => Promise<void>;
}) {
  const app = useRef<HTMLDivElement>(null);
  const [confirming, setConfirming] = useState<string | null>(null);
  const [answering, setAnswering] = useState<{ key: string; busy: boolean; error: string | null } | null>(null);
  const showToast = useContext(ToastContext);

  const interruption = snapshot?.flight?.interruption ?? null;
  // One per question, so a confirm or an error never carries over to the next one.
  const question = interruption
    ? `${snapshot!.flight!.id} ${interruption.at} ${interruption.cause} ${interruption.resumeWaiting}` : '';
  const confirm = !!interruption && confirming === question;
  const waiting = !!interruption?.resumeWaiting;
  // "Cancel this flight?" is held by flight, and is gone for good once that flight can't be cancelled.
  const cancellable = snapshot?.flight?.canCancel ? snapshot.flight.id : null;
  // The other way out of an open flight. Its dialog stays while the flight is open, whichever of the two is offered by then.
  const openFlight = snapshot?.flight?.status === 'open' ? snapshot.flight.id : null;
  const endable = cancellable ? null : openFlight;
  const [ending, setEnding] = useState<string | null>(null);
  if (ending && ending !== openFlight) setEnding(null);
  const endOpen = !!ending && ending === openFlight;
  const [cancelling, setCancelling] = useState<string | null>(null);
  const [cancelBusy, setCancelBusy] = useState(false);
  const [cancelRefused, setCancelRefused] = useState<{ flightId: string; words: string } | null>(null);
  if (cancelling && cancelling !== cancellable) setCancelling(null);
  const cancelOpen = !!cancelling && cancelling === cancellable;
  const asking = (!!interruption && (!waiting || confirm)) || cancelOpen || endOpen;
  const own = answering?.key === question ? answering : { busy: false, error: null };
  // Nothing is answered while the core can't be heard: what an answer does may have changed.
  const state = { busy: own.busy || lost, error: own.error };
  const { countdown, refused: keepRefused } = useCountdown(snapshot, lost);
  // The countdown closes an open sheet as it begins, as a question does: its button must not be left behind one.
  const { popups, sheet, openSheet, closeSheet, returnFocus } = usePopups(app, asking, !!countdown, { pinned: false, hide: () => {} });
  // The menu goes with the item, or a bar that keeps More would leave it open with other items.
  const couldCancel = useRef<string | null>(null);
  useLayoutEffect(() => {
    const offered = cancellable ? 'cancel' : endable ? 'end' : null;
    if (couldCancel.current && couldCancel.current !== offered && popups.open === 'more') popups.close();
    couldCancel.current = offered;
  });

  const askCancel = () => {
    // The menu goes here: during a countdown `asking` is already true and doesn't close it again.
    popups.close();
    setCancelRefused(null);
    if (cancellable) setCancelling(cancellable);
    else setEnding(endable);
  };
  const keepFlight = () => {
    setCancelRefused(null);
    returnFocus(app.current?.querySelector<HTMLElement>('[aria-controls="more"]') ?? null);
    setCancelling(null);
    setEnding(null);
  };
  const sendCancel = async () => {
    const flightId = (cancelling ?? ending)!;
    setCancelBusy(true);
    setCancelRefused(null);
    try {
      await (cancelling ? cancel(flightId) : plan(flightId, { type: 'endNow' }));
      setCancelling(null);
      setEnding(null);
    } catch (e) {
      setCancelRefused({ flightId, words: (e as Error).message });
    }
    setCancelBusy(false);
  };

  /** A refusal belongs to the answer that was given, not to the next step. */
  const ask = (next: string | null) => {
    setAnswering(null);
    setConfirming(next);
  };

  const send = async (action: 'resume' | 'end') => {
    setAnswering({ key: question, busy: true, error: null });
    // A late reply to an earlier question leaves the newer one alone.
    try {
      await answer(snapshot!.flight!.id, action, interruption!);
      setAnswering((now) => (now?.key === question ? null : now));
      setConfirming((now) => (now === question ? null : now));
    } catch (e) {
      setAnswering((now) => (now?.key === question ? { key: question, busy: false, error: (e as Error).message } : now));
    }
  };


  /** A refused clipboard says nothing: "Copied" would be untrue. */
  const copyText = async (text: string) => {
    try {
      await navigator.clipboard.writeText(text);
    } catch {
      return;
    }
    showToast({ title: 'Copied', body: text });
  };
  const copy = () => copyText(lastPosition(snapshot!)!);

  // "Not this time" is remembered in the page only, for this flight.
  const [dismissed, setDismissed] = useState<ReadonlySet<string>>(new Set());
  const wanted = snapshot ? simAsk(snapshot) : null;
  const asked = wanted && !dismissed.has(wanted.flightId) ? wanted : null;
  const seenAsk = useRef<string | null>(null);
  useEffect(() => {
    if (asked) {
      seenAsk.current = asked.flightId;
      return;
    }
    // Told only when the ask was on this page and the connection closed it.
    if (seenAsk.current && snapshot?.flight?.id === seenAsk.current && snapshot.sim.state !== 'off') {
      showToast({ title: `${snapshot.sim.name ?? snapshot.sim.lastName ?? 'MSFS'} is running`, body: 'wayPoint is connected to it.', icon: 'eye' });
    }
    seenAsk.current = null;
  });

  // One plan press at a time; a refusal is told until the next one.
  const [pressing, setPressing] = useState(false);
  const [refused, setRefused] = useState<{ flightId: string; words: string } | null>(null);
  // SimBrief is not to be asked yet: said in the place of "Read the plan again". The bar's press has no such place: a banner says it.
  const [planEarly, setPlanEarly] = useState<Wait | null>(null);
  const planWait = useWait(planEarly);
  const post = async (what: PlanPost, inBar = false) => {
    const flightId = snapshot!.flight!.id;
    setPressing(true);
    setRefused(null);
    setCancelRefused(null);
    try {
      await plan(flightId, what);
    } catch (e) {
      const wait = what.type === 'read' && !inBar && snapshot!.flight!.plan ? tooEarly(e) : null;
      if (wait) setPlanEarly(wait);
      else if (!__TABLET__ || (e as CoreError).code !== NOT_NOW) setRefused({ flightId, words: (e as Error).message });
    }
    setPressing(false);
  };

  // What wayPoint saw for itself is told as it closes.
  const held = useRef<{ flightId: string; toast: ToastText } | null>(null);
  const openAsks = useRef<{ flightId: string; ids: string[] } | null>(null);
  useEffect(() => {
    const flight = snapshot?.flight;
    if (!flight) return;
    const before = openAsks.current?.flightId === flight.id ? openAsks.current.ids : [];
    // The booking is told first: the jumpseat closes with it and would hide "plan picked up".
    const newly = (flight.asks ?? []).filter((a) => a.state === 'seen' && before.includes(a.id));
    const seen = newly.find((a) => a.id === 'makePlan') ?? newly[0];
    const toast = seen && closedToast(seen, flight);
    // In a critical phase no ask toast appears: the newest is kept for this flight and told with the first quiet-free snapshot.
    if (held.current && (held.current.flightId !== flight.id || flight.status === 'interrupted')) held.current = null;
    if (toast && flight.quiet) held.current = { flightId: flight.id, toast };
    else if (toast) showToast(toast);
    else if (held.current && !flight.quiet) {
      showToast(held.current.toast);
      held.current = null;
    }
    openAsks.current = { flightId: flight.id, ids: (flight.asks ?? []).filter((a) => a.state === 'current' || a.state === 'waiting').map((a) => a.id) };
  }, [snapshot]);


  const [front, setFront] = useState<string | null>(null);
  // An ask turning amber takes the bar from one brought forward by hand; another can be brought forward after that.
  const amber = !!snapshot?.flight?.asks?.some((a) => a.amber && (a.state === 'current' || a.state === 'waiting'));
  const wasAmber = useRef(false);
  useEffect(() => {
    if (amber && !wasAmber.current) setFront(null);
    wasAmber.current = amber;
  }, [amber]);
  // So does a booking: when wayPoint's window starts on it, and when it stops there. The booking ask itself, brought
  // forward, stays: behind a start ask it would otherwise go out of sight.
  const openAsk = (id: AskId) => snapshot?.flight?.asks?.find((a) => a.id === id && a.window && (a.state === 'current' || a.state === 'waiting'));
  const bookingAsk = openAsk('makePlan');
  const booking = bookingAsk?.window;
  const wasBooking = useRef(booking);
  useEffect(() => {
    if (booking && (!wasBooking.current || (booking === 'stopped' && wasBooking.current !== 'stopped')))
      setFront((held) => (held === bookingAsk!.id ? held : null));
    wasBooking.current = booking;
  }, [booking]);
  // A filing that needs the pilot comes forward the same way: a sign-in, or a stop.
  const filing = openAsk('submitFiling')?.window;
  const filingWants = filing === 'waiting' || filing === 'stopped';
  useEffect(() => {
    if (filingWants) setFront((held) => (held === 'submitFiling' ? held : null));
  }, [filingWants]);
  const screen = snapshot ? flightScreen(snapshot) : null;
  const dismiss = (flightId: string) => {
    seenAsk.current = null;
    setDismissed((held) => new Set([...held, flightId]));
  };
  const queue = snapshot ? askQueue(snapshot, asked, front) : null;
  const current = interruption ? null : queue?.current ?? null;
  const away = snapshot && !interruption ? awayBar(snapshot) : null;
  // Off VATSIM without having chosen it comes before the other asks, as far as it wants something.
  const offFirst = !!snapshot?.flight?.away?.unasked && !!away && !away.waits && !!(away.main || away.others);
  const awayAt = away && awayPlace(snapshot!.flight!.away!.step, away);
  const dispatch = ticketShown(snapshot) && screen?.stage !== 'resume';
  const coreOnCard = !!current && askPlace(current, snapshot!.flight?.start?.scenario, dispatch).at === 'card';
  const awayOnCard = awayAt?.at === 'card';
  // So does a connection that ended by itself, over an ask brought forward before it.
  const wasOff = useRef(false);
  useEffect(() => {
    if (offFirst && !wasOff.current) setFront(null);
    wasOff.current = offFirst;
  }, [offFirst]);
  // One card at most.
  const awayFirst = coreOnCard && front ? front === 'away' || (front !== current.id && offFirst) : offFirst;
  const onCard = waiting && !confirm ? 'waiting' : awayOnCard && (awayFirst || !coreOnCard) ? 'away' : coreOnCard ? 'core' : null;
  // The list names what is really in front; whichever of the two is behind can be brought forward.
  const back = (item: AskItem): AskItem => ({ ...item, state: 'later', when: 'Later' });
  const awayItem: AskItem | null = awayOnCard ? {
    id: 'away', ask: null, tool: withRole('network'), icon: 'headset', tint: 'slate', title: away!.title, byWayPoint: false,
    state: onCard === 'away' ? 'current' : 'later', when: onCard === 'away' ? 'Now, on this page' : 'Later',
  } : null;
  const behindAway = onCard === 'away' && coreOnCard;
  const behind = queue && onCard !== 'waiting' ? {
    ...queue,
    later: [...(behindAway ? [back(current!)] : onCard === 'core' && awayItem ? [awayItem] : []), ...queue.later],
    items: [...(awayItem ? [awayItem] : []), ...queue.items.map((i) => (behindAway && i === current ? back(i) : i))],
  } : null;
  const quietWhy = snapshot?.flight?.quiet
    ? snapshot.stage.id === 'taxiOut' || snapshot.stage.id === 'climb' ? 'From the take-off roll to 3,000 ft wayPoint raises nothing.' : 'On the approach, until off the runway, wayPoint raises nothing.' : null;
  const list = behind?.items.length ? <AskList queue={behind} onBring={setFront} over={!!onCard} why={quietWhy} /> : null;
  const more = onCard && list && <span className="wp-anchor"><MoreAsks queue={behind!} />{list}</span>;
  const onCopy = (text: string) => void copyText(text);
  const card = onCard === 'waiting' ? (
    <AskCard key="waiting" says={{
      tool: 'msfs2024', icon: 'plane', tint: 'azure', title: 'Load your aircraft at the last position', line: state.error ?? 'In MSFS, on the world map.', close: 'wayPoint will see it',
      actions: [{ words: 'End as incomplete…', disabled: state.busy, go: () => ask(question) },
        ...(lastPosition(snapshot!) ? [{ words: 'Copy position', icon: 'copy', primary: true, go: copy }] : [])],
    }} />
  ) : onCard === 'away' ? (
    <AskCard key={`away ${snapshot!.flight!.away!.step}`} more={more}
      says={awayAskProps(away!.reads && lost ? { ...away!, reads: false, line: SILENT } : away!, { busy: pressing || lost, post: (what) => void post(what), onCopy })} />
  ) : onCard === 'core' && current ? (current.ask
    ? <PlanAskCard key={current.id} item={current} snapshot={snapshot!} busy={pressing || lost} lost={lost} post={(what) => void post(what, true)} onCopy={onCopy} onBring={setFront} more={more} />
    : <AskCard key="sim" says={simAskProps(current.title, () => dismiss(asked!.flightId))} more={more} />) : null;
  const said = onCard === 'waiting' ? { id: 'waiting', words: `Load your aircraft at the last position. ${state.error ?? 'In MSFS, on the world map.'}`, now: false } : onCard === 'away' ? { id: `away ${away!.title}`, words: `${away!.title}. ${away!.line}`, now: false }
    : current ? { id: current.id, words: [current.title, current.ask?.id === 'makePlan' && snapshot!.flight!.planRead?.state === 'checking' ? readingWords('plan') : current.ask?.line].filter(Boolean).join('. '), now: !!current.ask?.countdown } : { id: null, words: '', now: false };
  // A refused cancel is told in its dialog; on the page once the dialog has gone. One refusal at most, so the other
  // banner slot stays for what wayPoint has to say.
  const told = [refused, cancelOpen || endOpen ? null : cancelRefused]
    .filter((r) => r && r.flightId === snapshot?.flight?.id)
    .slice(0, 1)
    .map((r) => ({ tone: 'needs-you' as const, icon: 'needs-you', title: r!.words, body: '' }));
  const offSince = snapshot?.flight?.offSince;
  const off = offSince && !away ? [{ tone: 'needs-you' as const, icon: 'needs-you', title: `You are off ${networkOf(snapshot!.flight!.start?.scenario)} since ${formatTime(offSince)}.`, body: "wayPoint doesn't see why. Check vPilot and connect again." }] : [];
  const lines = usePageBanners([...off, ...told], snapshot, lost, true);
  const messages = snapshot?.flight?.messages;
  const atc = messages && <AtcCard messages={messages} disabled={pressing || lost} onClear={() => void post({ type: 'clearMessages' })} />;
  const go = useContext(PlacesContext);
  const page = snapshot && !dispatch ? flightPage(snapshot, lost) : null;
  const pass = !!page && passShown(snapshot);
  const brief = snapshot ? briefBox(snapshot, dispatch ? openLeg(snapshot, lost).also : page?.leg.also ?? []) : null;
  const layer = useRef<HTMLDivElement>(null);
  const offBlocks = page?.leg.leg === 'taxiOut' && !interruption;
  const top = useTear(offBlocks, layer);
  const atStand = useRef<string | null>(null);
  const rises = offBlocks && atStand.current === snapshot?.flight?.id;
  useEffect(() => { if (!offBlocks) atStand.current = pass ? snapshot!.flight!.id : null; });
  const section = snapshot && screen?.section && (
    <PrepareSection section={screen.section} planWait={planWait} disabled={pressing || lost}
      onAction={(what) => void post(what === 'open' ? { type: 'open' } : what === 'filingRead' ? { type: 'filingRead' } : what === 'read' ? { type: 'read' } : {
        type: 'useAirports', requestId: snapshot.flight!.plan!.requestId,
        from: snapshot.flight!.start!.from, to: snapshot.flight!.start!.to,
      })} />
  );
  const band = page && (
    <FlightBand band={page.band} leg={page.leg} callsign={page.callsign} route={page.route} ends={page.ends} type={page.type} letterAt={page.letterAt} up={rises}
      onDebrief={screen!.saved ? () => onDebrief(snapshot!.flight!.id) : null} />
  );
  return (
    <PopupsContext.Provider value={popups}>
      <div className="wp-app wp-app--strip" ref={app}>
        <NavRail snapshot={snapshot} />
        <Header snapshot={snapshot} toolsOpen={sheet === 'tools'} onTools={(from) => openSheet('tools', from)}
          ticket={dispatch}
          more={snapshot && (
            <MoreMenu briefing={{ figures: !!snapshot.setup.briefFigures, onFigures: lost ? null : onFigures }} queue={behind} count={!onCard} list={onCard ? null : list} onRecord={(from) => openSheet('record', from)} onFlows={dispatch ? () => go('flows') : null}
              onCancel={cancellable && !lost ? askCancel : null} onEnd={endable && !lost ? askCancel : null} />
          )}
          network={{
            word: awayAt?.at === 'mark' && !away?.quiet && !lost ? awayAt.word : null,
            onTrack: snapshot?.flight?.network?.canTrack && !lost ? () => { if (!pressing) void post({ type: 'track' }); } : null,
            onLeave: snapshot?.flight?.canStepAway && !lost ? () => { if (!pressing) void post({ type: 'away', press: 'leave' }); } : null,
            onBack: away?.quiet && away.main && !lost ? () => { if (!pressing) void post(away.main!.what); } : null,
          }} />
        {/* After the header in the order of Tab; it stands over every page of the flight, and under a sheet or a dialog. */}
        {card}
        <Banner banners={lines} />
        <main className="wp-app__main">
          {snapshot && screen && (
            <div className="wp-app__content ol-page" data-ask={card ? '' : undefined}>
              <h1 className="wp-visually-hidden" tabIndex={-1}>{dispatch ? ticketView(snapshot, queue!, front).open.title : page!.leg.title}</h1>
              {/* A plan that is not the flight as it was typed is the one thing that stands over the flight. */}
              {section}
              {atc}
              {dispatch ? (
                <>
                  <Ticket snapshot={snapshot} busy={pressing || lost} lost={lost} planWait={planWait} queue={queue!} front={front} onFront={setFront} post={(what) => void post(what)}
                    onCopy={onCopy} onStop={openFlight && !lost ? askCancel : null} onDismissSim={() => { if (asked) dismiss(asked.flightId); }} />
                  <Boxes>
                    {brief && <BriefBox brief={brief} />}
                    {/* The arrival's is hours too early here: the brief tells of it. */}
                    {ticketWeather(snapshot).slice(0, brief ? 1 : undefined).map((w) => <WeatherCard card={w} key={w.title} />)}
                    {atcBox(snapshot) && <AtcBox atc={atcBox(snapshot)!} />}
                  </Boxes>
                </>
              ) : page && (
                <>
                  {pass ? <BoardingPass snapshot={snapshot} queue={queue!} busy={pressing || lost} planWait={planWait} post={(what) => void post(what)} top={top}>{band}</BoardingPass> : band}
                  {screen.stage === 'resume' && <ResumeBoard snapshot={snapshot} />}
                  {runShown(snapshot.flight?.starting) && <StartingRun snapshot={snapshot} disabled={pressing || lost} press={(type) => void post({ type })} />}
                  <Boxes>
                    {screen.stage !== 'resume' && (brief ? <BriefBox brief={brief} /> : page.leg.also.length > 0 && <AlsoBox rows={page.leg.also} />)}
                    {/* One column: the way to the next gate, its weather, and under it the arrival's. */}
                    {page.sector ? (
                      <div className="ol-stack">
                        {page.ahead.length > 0 && <RouteBox items={page.ahead} />}
                        <SectorCard card={page.sector} />
                        {page.weather && <WeatherCard card={page.weather} />}
                      </div>
                    ) : page.weather && <WeatherCard card={page.weather} />}
                    {atcBox(snapshot) && page.leg.leg !== 'onStand' && <AtcBox atc={atcBox(snapshot)!} />}
                  </Boxes>
                </>
              )}
            </div>
          )}
        </main>
        <AskSaid {...said} />
        <div ref={layer} />
        {snapshot && screen && (
          <>
            <ToolsSheet snapshot={snapshot} open={sheet === 'tools'} onClose={closeSheet} countdown={countdown} refused={keepRefused} />
            <div className="wp-app__scrim" onClick={closeSheet} />
            {sheet === 'record' && <div className="wp-dialog-backdrop" onClick={closeSheet} />}
            <RecordSheet snapshot={snapshot} open={sheet === 'record'} onClose={closeSheet} countdown={countdown} refused={keepRefused} />
            {cancelOpen && <CancelDialog planned={hasPlan(snapshot.flight?.start?.scenario)} answering={{ busy: cancelBusy || lost, error: cancelRefused?.words ?? null }} countdown={countdown} refused={keepRefused} onKeep={keepFlight} onCancel={() => void sendCancel()} />}
            {endOpen && <EndNowDialog since={formatTime(snapshot.flight!.startedAt)} answering={{ busy: cancelBusy || lost, error: cancelRefused?.words ?? null }} countdown={countdown} refused={keepRefused} onKeep={keepFlight} onEnd={() => void sendCancel()} />}
            {!cancelOpen && !endOpen && asking && (confirm
              ? <EndConfirm key={`confirm ${question}`} snapshot={snapshot} answering={state} countdown={countdown} refused={keepRefused}
                onKeep={() => ask(null)} onEnd={() => send('end')} />
              : <RecoveryDialog key={question} snapshot={snapshot} answering={state} countdown={countdown} refused={keepRefused}
                onResume={() => send('resume')} onEnd={() => ask(question)} />)}
          </>
        )}

      </div>
    </PopupsContext.Provider>
  );
}
