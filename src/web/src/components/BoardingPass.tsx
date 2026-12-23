import { Fragment, useLayoutEffect, useRef, type CSSProperties, type ReactNode, type RefObject } from 'react';
import { listCalls, type PlanPost } from '../answer.ts';
import type { AskQueueView } from '../asks.ts';
import { passLines } from '../events.ts';
import { callsignOf } from '../flightPage.ts';
import { shortTime } from '../flyModel.ts';
import type { Snapshot } from '../state.ts';
import { ticketView, type TicketStepView } from '../ticket.ts';
import { twinLine } from '../twin.ts';
import { useEvents } from '../useEvents.ts';
import { usePopup } from '../usePopups.ts';
import { durationText, isAirline, isOnline, kindIcons, kindNameOf, switchesOf } from '../viewModel.ts';
import { TicketAircraft } from './AircraftShape.tsx';
import { ChartsButton } from './ChartsButton.tsx';
import { flownType } from '../wallpaperAircraft.ts';
import { Icon } from './Icon.tsx';
import { Reading } from './Reading.tsx';
import { Skyline } from './Skyline.tsx';
import { Apt, PassEvents } from './StartScreen.tsx';
import { TicketStep, type StepProps } from './TicketStep.tsx';

/** An end of the route nothing has named yet. */
const Unknown = ({ airline, words }: { airline: boolean; words: string }) => (airline
  ? <><span className="fx-route__ghost" aria-hidden="true">• • • •</span><span className="fx-route__city">comes from your booking</span></>
  : <span className="fx-route__city">{words}</span>);

/** The flight's own line on both passes: who, which aircraft, how many aboard. */
function Head({ snapshot, children }: { snapshot: Snapshot; children?: ReactNode }) {
  const flight = snapshot.flight!;
  const scenario = flight.start?.scenario;
  const airline = isAirline(scenario);
  const { kind } = switchesOf(scenario ?? 'justFly');
  const pax = flight.plan?.paxCount;
  const facts = [[flight.plan?.aircraftIcao ?? flight.values?.aircraftType?.value, flight.plan?.registration ?? flight.values?.registration?.value].filter(Boolean).join(' '),
    pax == null ? null : `${pax} ${pax === 1 ? 'passenger' : 'passengers'}`].filter(Boolean).join(' · ');
  return (
    <div className="fx-pass__head">
      <p className="fx-pass__flight"><b>{kind === 'free' ? 'Free flight' : callsignOf(snapshot) ?? (airline && !flight.plan ? `${kindNameOf(scenario!)} flight` : 'No callsign yet')}</b>{airline ? snapshot.lists?.airline?.name ?? null : kind === 'free' ? 'no plan' : null}</p>
      <span className="ol-tk__facts">{facts}</span>
      {children}
      <span className="fx-tag"><Icon name={kindIcons[kind]} />{kindNameOf(scenario ?? 'justFly')}</span>
    </div>
  );
}

function Route({ snapshot, says, children }: { snapshot: Snapshot; says: boolean; children: ReactNode }) {
  const flight = snapshot.flight!;
  const airline = isAirline(flight.start?.scenario);
  const free = switchesOf(flight.start?.scenario ?? 'justFly').kind === 'free';
  const fromPlan = says && airline && !!flight.plan;
  const named = snapshot.lists?.airline?.name ?? 'your airline';
  const [from, to] = [flight.start?.from ?? flight.plan?.from ?? '', flight.start?.to ?? flight.plan?.to ?? ''];
  return (
    <div className="fx-route" role="group" aria-label="Route">
      <Apt code={from} tag={fromPlan} says={!says || !airline ? null : fromPlan ? 'from your plan' : from ? `where ${named} has you` : null}><Unknown airline={airline} words="Not set" /></Apt>
      <div className="fx-route__leg"><span className="fx-route__line">{children}</span></div>
      <Apt code={to} to tag={fromPlan} says={!says || !airline ? null : fromPlan ? 'from your plan' : to ? 'from the flight you picked' : null}><Unknown airline={airline} words={free ? 'Anywhere' : 'Not set'} /></Apt>
      {/* The two cities on a band of their own under the words; an end nobody named yet draws the airfield. */}
      <div className="fx-route__art" aria-hidden="true"><Skyline code={from} /><Skyline code={to} /></div>
    </div>
  );
}

const noAirports = new Set<string>();
/** The departure the flight passes on, when it is a whole time; else now. */
const departureAt = (value: string | null | undefined, now: string) => (value && /^\d{4}-\d\d-\d\dT/.test(value) ? value : now);

const Mark = ({ step }: { step: TicketStepView }) => <span className="ol-chip__mark">{step.state === 'done' && step.fact !== 'Skipped' ? <Icon name="check" /> : step.number}</span>;

/** "Read the plan again", with its reading sign and the wait SimBrief asks for. */
export function ReadPlanAgain({ snapshot, busy, planWait, post, primary }: { snapshot: Snapshot; busy: boolean; planWait?: string | null; post: (what: PlanPost) => void; primary?: boolean }) {
  const { planRead, plan } = snapshot.flight!;
  const reading = planRead?.state === 'checking';
  if (planWait && !reading) return <span className="wp-read-line__wait" role="status">{planWait}</span>;
  return (
    <>
      {plan && planRead?.state === 'failed' && <span className="wp-read-line__wait" role="status">{planRead.message ?? "SimBrief can't be read"}.</span>}
    <button type="button" className={primary ? 'wp-button wp-button--primary' : 'wp-button wp-button--ghost ol-tk__again'} disabled={busy || reading} aria-busy={reading || undefined} onClick={() => post({ type: 'read' })}>
      {reading ? <Reading id="plan" inside /> : 'Read the plan again'}
    </button>
    </>
  );
}

/** The page while Dispatch runs: the pass with its five steps, one of them open. */
export function Ticket({ queue, front, planWait, onStop, loadEvents = listCalls.events, ...props }: Omit<StepProps, 'step'> & {
  queue: AskQueueView; front: string | null;
  /** Why SimBrief may not be read now. */
  planWait?: string | null;
  /** Null while the flight can't be stopped. */
  onStop: (() => void) | null; loadEvents?: typeof listCalls.events;
}) {
  const { snapshot, busy, post, onFront } = props;
  const { view: events } = useEvents(loadEvents, true);
  const flight = snapshot.flight!;
  const start = flight.start!;
  const online = isOnline(start.scenario);
  const { steps, open, done } = ticketView(snapshot, queue, front);
  const twin = twinLine(flight.twin);
  // Who is online stands in its own box under the ticket.
  const lines = passLines(start.from ?? '', start.to ?? '', departureAt(flight.values?.departureTime?.value, snapshot.now), events, online, noAirports).filter((l) => l.kind !== 'atc');
  const unread = open.waits.length > 0;
  const differs = flight.checks?.find((c) => c.id === 'aircraft' && c.state === 'differs')?.note;
  return (
    <section className="fx-pass fx-pass--flight ol-tk" aria-label="Your flight">
      <Head snapshot={snapshot} />
      <Route snapshot={snapshot} says><TicketAircraft type={flownType(flight)} /></Route>
      {differs && <p className="wp-plan__check" data-status="mismatch" role="status"><Icon name="mismatch" />{differs}</p>}
      <PassEvents lines={lines} />
      {twin?.whole && <p className="fx-pass__twin">{twin.words}{twin.attribution && <small>{twin.attribution}</small>}</p>}
      <div className="fx-pass__tear" aria-hidden="true" />
      <div className="fx-pass__stub">
        <div className="ol-legs ol-steps" role="group" aria-label="Dispatch" style={{ '--gates': steps.length } as CSSProperties}>
          {steps.map((step) => (step.state === 'open' ? (
            <Fragment key={step.id}>
              <span className="ol-here"><Icon name={step.icon} />{step.name}</span>
              <TicketStep key={open.id} step={open} {...props} />
            </Fragment>
          ) : step.needs ? (
            <button type="button" className="ol-chip ol-chip--step" data-state="needs" key={step.id} onClick={() => onFront(step.needs!.id)}>
              <span className="ol-chip__mark"><Icon name="hand" /></span><span className="ol-chip__name">{step.name}</span><span className="ol-chip__note">Needs you</span>
            </button>
          ) : (
            <span className="ol-chip ol-chip--step" data-state={step.state} key={step.id}>
              <Mark step={step} /><span className="ol-chip__name">{step.name}</span>{step.fact && <span className="ol-chip__note">{step.fact}</span>}
            </span>
          )))}
        </div>
        <div className="fx-go ol-tk__go">
          <p className="fx-go__text" role="status"><span className="fx-go__sub">{[done, onStop ? `Stop ends here${isAirline(start.scenario) ? '; the booking stays on vAMSYS' : ''}.` : null].filter(Boolean).join(' ')}</span></p>
          <div className="fx-go__actions">
            <ChartsButton snapshot={snapshot} />
            {/* The ask of the plan has its own press that reads it. */}
            {((flight.plan && onStop) || (unread && !open.ask)) && <ReadPlanAgain snapshot={snapshot} busy={busy} planWait={planWait} post={post} primary={unread} />}
            {onStop && <button type="button" className="wp-button fx-dispatch fx-stop" onClick={onStop}><Icon name="stopped" />Stop</button>}
          </div>
        </div>
      </div>
    </section>
  );
}

/** At the stand until off blocks: the same pass, its stub is the flight's band. */
export function BoardingPass({ snapshot, queue, busy, planWait, post, top, children }: {
  snapshot: Snapshot; queue: AskQueueView; busy: boolean; planWait?: string | null; post: (what: PlanPost) => void;
  /** The part over the tear line, for the moment it is torn off. */
  top: RefObject<HTMLDivElement | null>; children: ReactNode;
}) {
  const popups = usePopup();
  const open = popups.open === 'dispatched';
  const flight = snapshot.flight!;
  const { plan, start } = flight;
  const { steps, done } = ticketView(snapshot, queue, null);
  const free = switchesOf(start!.scenario).kind === 'free';
  const times = plan?.times;
  return (
    <section className="fx-pass fx-pass--flight ol-tk ol-pass" aria-label="Your boarding pass">
      <div ref={top}>
        <Head snapshot={snapshot}>
          {!free && (
            <span className="wp-anchor">
              <button type="button" className="wp-button wp-button--ghost wp-button--sm ol-pass__done" aria-expanded={open} aria-controls="dispatched" onClick={() => popups.toggle('dispatched')}>Dispatched</button>
              <span className="wp-popover ol-pass__steps" role="dialog" aria-label="Dispatched" id="dispatched" data-align="end" hidden={!open}>
                <span className="wp-popover__title">{done || 'Dispatched'}</span>
                <dl className="wp-measure__rows">
                  {steps.map((s) => <div key={s.id}><dt>{s.name}</dt><dd>{s.fact ?? (s.state === 'done' ? 'Done' : 'To come')}</dd></div>)}
                </dl>
                {plan && <span className="wp-popover__footer">{flight.planRead?.status && `${flight.planRead.status.line}. `}Plan read {shortTime(plan.pickedAt)}Z <ReadPlanAgain snapshot={snapshot} busy={busy} planWait={planWait} post={post} /></span>}
              </span>
            </span>
          )}
          <ChartsButton snapshot={snapshot} small />
        </Head>
        <Route snapshot={snapshot} says={false}>
          {times?.takeOff && times.landing
            ? <span className="ol-pass__time"><Icon name="timer" /><b>{durationText(Date.parse(times.landing) - Date.parse(times.takeOff))}</b> <span className="wp-vital__flag">plan</span></span> : <Icon name="plane" />}
        </Route>
      </div>
      <div className="fx-pass__tear" aria-hidden="true" />
      <div className="fx-pass__stub">{children}</div>
    </section>
  );
}

/**
 * Off blocks: the top of the pass is torn off. Only where this page saw it at the stand just before; with reduced motion
 * and after opening the page nothing moves. The copy that flies off says nothing and takes no press.
 */
export function useTear(tears: boolean, layer: RefObject<HTMLElement | null>): RefObject<HTMLDivElement | null> {
  const top = useRef<HTMLDivElement>(null);
  const last = useRef<{ node: HTMLElement; at: DOMRect } | null>(null);
  useLayoutEffect(() => {
    const was = last.current;
    last.current = top.current ? { node: top.current, at: top.current.getBoundingClientRect() } : null;
    if (top.current || !was || !tears || !layer.current) return;
    const torn = was.node.cloneNode(true) as HTMLElement;
    torn.querySelectorAll('[id]').forEach((n) => n.removeAttribute('id'));
    torn.setAttribute('aria-hidden', 'true');
    torn.setAttribute('inert', '');
    torn.className = 'fx-pass fx-pass--flight ol-tk ol-torn';
    Object.assign(torn.style, { left: `${was.at.left}px`, top: `${was.at.top}px`, width: `${was.at.width}px` });
    const on = layer.current;
    on.append(torn);
    window.setTimeout(() => torn.remove(), 900);
  });
  return top;
}
