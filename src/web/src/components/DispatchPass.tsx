import { listCalls, type PlanPost } from '../answer.ts';
import { passLines } from '../events.ts';
import { CANT_TELL, chainProgress, shortTime, type ChainId } from '../flyModel.ts';
import type { FlightValue, Snapshot } from '../state.ts';
import { runHalted, startNames } from '../startRun.ts';
import { twinLine } from '../twin.ts';
import { isAirline, isOnline, kindIcons, kindNames, switchesOf } from '../viewModel.ts';
import { ChartsButton, chartsOf } from './ChartsButton.tsx';
import { Icon } from './Icon.tsx';
import { Reading } from './Reading.tsx';
import { useNarrow } from './ScenarioCards.tsx';
import { Apt, Chain, NoneFacts, PassEvents } from './StartScreen.tsx';
import { useEvents } from '../useEvents.ts';

const noAirports = new Set<string>();

/** A passed-on value as it is shown: the plan's is tagged "plan", one that can't be read says so. */
function said(value: FlightValue | undefined): { text: string; plan: boolean } {
  if (!value?.value) return { text: CANT_TELL, plan: false };
  return { text: value.value, plan: value.source === 'plan' };
}

/** A time the core passes on whole is shown as the clock with Z. */
const timeSaid = (v: { text: string; plan: boolean }) =>
  (v.text === CANT_TELL || !/^\d{4}-\d\d-\d\dT/.test(v.text) ? v : { ...v, text: `${shortTime(v.text)}Z` });

function Fact({ name, value, mono }: { name: string; value: { text: string; plan: boolean }; mono?: boolean }) {
  return (
    <div>
      <dt>{name}</dt>
      <dd className={mono ? 'fx-mono' : undefined}>{value.text}{value.plan && <small> plan</small>}</dd>
    </div>
  );
}

const doing: Record<ChainId, string> = {
  book: 'booking on vAMSYS', plan: 'making the plan', file: 'filing on VATSIM', start: 'starting your apps', connect: 'connecting to VATSIM', record: 'recording the flight',
};
const did: Partial<Record<ChainId, string>> = { book: 'booked', plan: 'planned', file: 'filed' };

/** An end of the route nothing has named yet. */
export const Unknown = ({ airline, words }: { airline: boolean; words: string }) => (airline
  ? <><span className="fx-route__ghost" aria-hidden="true">• • • •</span><span className="fx-route__city">comes from your booking</span></>
  : <span className="fx-route__city">{words}</span>);

/** "Booked and planned." from the steps that are through. */
function doneWords(ids: ChainId[]): string {
  const said = ids.map((id) => did[id]).filter((v): v is string => !!v);
  const words = said.length > 1 ? `${said.slice(0, -1).join(', ')} and ${said.at(-1)}` : said[0];
  return words ? `${words[0].toUpperCase()}${words.slice(1)}. ` : '';
}

/**
 * After Dispatch: the same pass, with the chain as the progress and Stop. Stop cancels the flight in wayPoint; it never
 * cancels or changes the booking. The real flight of the booked route is said on it.
 */
export function DispatchPass({ snapshot, onStop, busy = false, planWait, post, loadEvents = listCalls.events }: {
  /** Why SimBrief may not be read now. */
  planWait?: string | null;
  busy?: boolean; post?: (what: PlanPost) => void;
  snapshot: Snapshot; onStop: (() => void) | null; loadEvents?: typeof listCalls.events;
}) {
  const { view: events } = useEvents(loadEvents, true);
  const flight = snapshot.flight!;
  const start = flight.start!;
  const values = flight.values;
  const airline = isAirline(start.scenario);
  const { kind } = switchesOf(start.scenario);
  const steps = chainProgress(snapshot, startNames(flight.starting) || 'Sim and your apps');
  const done = steps.filter((s) => s.state === 'done' || s.state === 'off').length;
  const current = steps.find((s) => s.state !== 'done' && s.state !== 'off');
  const needs = steps.find((s) => s.state === 'needs');
  const twin = twinLine(flight.twin);
  const callsign = values?.callsign?.value ?? flight.plan?.callsign ?? null;
  const title = done === steps.length ? flight.pegasusNotStarted ?? 'Dispatched. Every step is done.'
    : needs ? `${needs.name} needs you: see ${needs.id === 'start' && runHalted(flight.starting) && !flight.starting?.missing.length ? 'Starting your apps' : 'the ask above'}`
      : `Step ${steps.indexOf(current!) + 1} of ${steps.length}: ${current!.id === 'start' && current!.state === 'waiting' && flight.starting ? current!.tool : doing[current!.id]}`;
  const narrow = useNarrow();
  const ask = flight.asks?.find((a) => a.id === 'makePlan' && (a.state === 'current' || a.state === 'waiting') && !a.window);
  const fromPlan = airline && !!flight.plan;
  // Before the plan is there nothing is known of the airline's flight.
  const waits = !flight.plan ? (airline ? 'From your booking' : 'With the plan') : null;
  const none = airline && waits ? waits : CANT_TELL;
  const airlineSays = airline ? snapshot.lists?.airline?.name ?? 'your airline' : null;
  return (
    <section className="fx-pass fx-pass--flight" aria-label="Your flight">
      <div className="fx-pass__head">
        <p className="fx-pass__flight"><b>{kind === 'free' ? 'Free flight' : callsign ?? (airline && !flight.plan ? 'vAMSYS flight' : CANT_TELL)}</b>{airline ? snapshot.lists?.airline?.name ?? (flight.plan ? null : 'picked in vAMSYS') : kind === 'free' ? 'no plan' : 'your callsign'}</p>
        <span className="fx-tag"><Icon name={kindIcons[kind]} />{kindNames[kind]}</span>
      </div>
      <div className="fx-route" role="group" aria-label="Route">
        <Apt code={start.from ?? ''} tag={fromPlan} says={!airline ? null : fromPlan ? 'from your plan' : start.from ? `where ${airlineSays} has you` : null}>
          <Unknown airline={airline} words={CANT_TELL} />
        </Apt>
        <div className="fx-route__leg"><span className="fx-route__line"><Icon name="plane" /></span></div>
        <Apt code={start.to ?? ''} tag={fromPlan} says={!airline ? null : fromPlan ? 'from your plan' : start.to ? 'from the flight you picked' : null} to>
          <Unknown airline={airline} words={kind === 'free' ? 'Anywhere' : CANT_TELL} />
        </Apt>
      </div>
      {kind === 'free' ? <NoneFacts /> : <dl className="fx-facts">
        <Fact name="Aircraft" mono={none === CANT_TELL} value={{
          text: [values?.registration?.value, values?.aircraftType?.value].filter(Boolean).join(' ') || none,
          plan: values?.registration?.source === 'plan' || values?.aircraftType?.source === 'plan',
        }} />
        {kind === 'simbrief' && !flight.plan && <Fact name="SimBrief profile" value={{ text: flight.simBriefProfile ?? 'Default', plan: false }} />}
        <Fact name="Departure" mono={none === CANT_TELL} value={values?.departureTime?.value ? timeSaid(said(values.departureTime)) : { text: none, plan: false }} />
        {(!airline || waits) && <Fact name="Network" value={{ text: isOnline(start.scenario) ? 'VATSIM' : 'Offline, nothing filed', plan: false }} />}
        {!(airline && waits) && <Fact name={airline ? 'By the airline' : 'By SimBrief'} value={{
          text: [flight.plan?.paxCount != null ? `${flight.plan.paxCount} pax` : null,
            flight.plan?.initialAltitudeFt != null ? `FL${String(Math.round(flight.plan.initialAltitudeFt / 100)).padStart(3, '0')}` : null].filter(Boolean).join(' · ') || (waits ?? CANT_TELL),
          plan: !!flight.plan,
        }} />}
      </dl>}
      <PassEvents lines={passLines(start.from ?? '', start.to ?? '', departureAt(values?.departureTime?.value, snapshot.now), events, isOnline(start.scenario), noAirports)} />
      {twin && (
        <p className="fx-pass__twin">{twin.words}{twin.attribution && <small>{twin.attribution}</small>}</p>
      )}
      <div className="fx-pass__tear" aria-hidden="true" />
      <div className="fx-pass__stub">
        <Chain steps={steps} />
        <div className="fx-bar" style={{ ['--progress' as string]: done / steps.length }} aria-hidden="true"><i /></div>
        <div className="fx-go">
          <p className="fx-go__text" role="status">
            <span className="fx-go__title">{ask ? ask.title : title}</span>
            <span className="fx-go__sub">{doneWords(steps.filter((s) => s.state === 'done').map((s) => s.id))}{onStop ? `Stop ends here${airline ? '; the booking stays on vAMSYS' : ''}.` : ''}</span>
          </p>
          {(onStop || chartsOf(snapshot)) && (
            <div className="fx-go__actions">
              <ChartsButton snapshot={snapshot} />
              {onStop && flight.plan && post && !flight.active && !narrow && kind !== 'free' && (
                planWait && flight.planRead?.state !== 'checking' ? <span className="wp-read-line__wait" role="status">{planWait}</span> : <button type="button" className="wp-button wp-button--ghost" disabled={busy || flight.planRead?.state === 'checking'}
                  aria-busy={flight.planRead?.state === 'checking' || undefined} onClick={() => post({ type: 'read' })}>{flight.planRead?.state === 'checking' ? <Reading id="plan" inside /> : 'Read the plan again'}</button>
              )}
              {onStop && <button type="button" className="wp-button fx-dispatch fx-stop" onClick={onStop}><Icon name="stopped" />Stop</button>}
            </div>
          )}
        </div>
      </div>
    </section>
  );
}

/** The departure the flight passes on, when it is a whole time; else now. */
export const departureAt = (value: string | null | undefined, now: string) => (value && /^\d{4}-\d\d-\d\dT/.test(value) ? value : now);
