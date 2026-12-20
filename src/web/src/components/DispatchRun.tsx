import { useContext, useRef, useState, type ReactNode } from 'react';
import { listCalls, type PlanPost } from '../answer.ts';
import type { AskItem, AskQueueView } from '../asks.ts';
import { runRows, together, withoutPress, type RunRow } from '../dispatchRun.ts';
import { passLines, readTime } from '../events.ts';
import { shortTime } from '../flyModel.ts';
import type { FlightValue, Snapshot } from '../state.ts';
import { gateDone, rowSays, runHalted, runSays, startName } from '../startRun.ts';
import { twinLine } from '../twin.ts';
import { useEvents } from '../useEvents.ts';
import { usePopup } from '../usePopups.ts';
import { ReportContext } from '../useReport.ts';
import { useRunMotion } from '../useRunMotion.ts';
import { isAirline, isOnline, kindIcons, kindNames, switchesOf } from '../viewModel.ts';
import { Ways, type AskAction, type AskProps } from './AskBar.tsx';
import { ChartsButton, chartsOf } from './ChartsButton.tsx';
import { departureAt, Unknown } from './DispatchPass.tsx';
import { Icon } from './Icon.tsx';
import { usePlanAsk } from './PlanAskBar.tsx';
import { Reading, Status } from './Reading.tsx';
import { usePhone } from './ScenarioCards.tsx';
import { besideSays, simRow } from './StartingRun.tsx';
import { Apt, PassEvents } from './StartScreen.tsx';
import { ToolTile } from './ToolTile.tsx';

const noAirports = new Set<string>();
const Tick = () => <svg className="wp-tick" viewBox="0 0 24 24" aria-hidden="true"><path d="M5 12.5l4.5 4.5L19 7" pathLength="24" /></svg>;

export interface RunProps {
  snapshot: Snapshot; busy: boolean; lost: boolean; queue: AskQueueView;
  /** The ask brought forward by hand. */
  front: string | null; onFront: (id: string | null) => void;
  /** Why SimBrief may not be read now. */
  planWait?: string | null;
  post: (what: PlanPost) => void; onCopy: (text: string) => void;
  /** Null while the flight can't be stopped. */
  onStop: (() => void) | null;
  onRecord: (from: HTMLElement) => void; onFlows: () => void;
  /** "Not this time" to the page's own ask to start the sim. */
  onDismissSim: () => void;
  loadEvents?: typeof listCalls.events;
}

/**
 * Fly while Dispatch runs: the ticket is the page. Its stub lists the steps, and the one that is live is open, with its
 * sentence and its one filled button. Nothing else on the page asks for anything.
 */
export function DispatchRun(props: RunProps) {
  const { snapshot, queue, front, onStop } = props;
  const phone = usePhone();
  const { rows: all, later } = runRows(snapshot, queue, front);
  const rows = phone ? together(all) : all;
  const [unfolded, setUnfolded] = useState<'start' | 'later' | null>(null);
  const toggle = (id: 'start' | 'later') => setUnfolded((now) => (now === id ? null : id));
  const box = useRef<HTMLDivElement>(null);
  useRunMotion(box, [...rows.map((r) => `${r.key} ${r.state} ${r.tone} ${r.open}`), unfolded, later.length].join('|'));
  return (
    <section className="fx-pass fx-pass--run" aria-label="Your flight">
      <div className="fx-paper" aria-hidden="true" />
      <Flight {...props} />
      <div className="fx-stub" ref={box}>
        <ol className="fx-steps" aria-label="Dispatch">
          {rows.map((row, i) => (
            <Step key={row.key} row={row} before={rows[i - 1]} unfolded={unfolded === 'start'} onUnfold={() => toggle('start')} {...props} />
          ))}
          {later.length > 0 && (
            <Later items={later} open={unfolded === 'later'} onToggle={() => toggle('later')} onBring={(id) => { setUnfolded(null); props.onFront(id); }} />
          )}
        </ol>
        {(onStop || chartsOf(snapshot)) && (
          <div className="fx-foot" data-row="foot">
            {onStop && <button type="button" className="wp-button" onClick={onStop}><Icon name="stopped" />Stop</button>}
            {onStop && <p>Ends the flight here.{isAirline(snapshot.flight!.start?.scenario) ? ' Your booking stays on vAMSYS.' : ''}</p>}
            <ChartsButton snapshot={snapshot} />
          </div>
        )}
      </div>
    </section>
  );
}

/* ---------- the flight ---------- */

/** Where the whole ticket is the plan's, only a value from elsewhere names its source; before the plan, only the plan's own. */
function Value({ name, from, planned, none = 'Not on the plan', children }: { name: string; from?: FlightValue; planned?: boolean; none?: string; children?: string | number | null }) {
  const source = from?.value && from.source && from.source !== 'pilot' && (from.source === 'plan') !== !!planned ? from.source : null;
  return <div><dt>{name}</dt><dd className={children == null ? 'fx-facts__none' : 'fx-mono'}>{children ?? none}{source && <small> {source}</small>}</dd></div>;
}

const clockOf = (v: string) => (/^\d{4}-\d\d-\d\dT/.test(v) ? `${shortTime(v)}Z` : v);

function Flight({ snapshot, busy, planWait, post, onRecord, onFlows, loadEvents = listCalls.events }: RunProps) {
  const { view: events } = useEvents(loadEvents, true);
  const popups = usePopup();
  const [details, setDetails] = useState(false);
  const flight = snapshot.flight!;
  const { plan, values } = flight;
  const start = flight.start!;
  const airline = isAirline(start.scenario);
  const online = isOnline(start.scenario);
  const { kind } = switchesOf(start.scenario);
  const callsign = values?.callsign?.value ?? plan?.callsign ?? null;
  const twin = twinLine(flight.twin);
  // Only a line that has something to say.
  const lines = passLines(start.from ?? '', start.to ?? '', departureAt(values?.departureTime?.value, snapshot.now), events, online, noAirports)
    .filter((l) => l.kind !== 'atc' || events?.atc);
  // Before the plan is there nothing is known of the airline's flight.
  const none = plan ? 'Not on the plan' : airline ? 'From your booking' : 'With the plan';
  const aircraft = [values?.registration?.value, values?.aircraftType?.value].filter(Boolean).join(' ');
  const off = values?.departureTime?.value ? clockOf(values.departureTime.value) : null;
  const more = popups.open === 'more';
  const reading = flight.planRead?.state === 'checking';
  return (
    <div className="fx-flight" data-details={details ? '' : undefined}>
      <div className="fx-flight__head">
        <b className={callsign && kind !== 'free' ? 'fx-mono' : undefined}>{kind === 'free' ? 'Free flight' : callsign ?? (airline && !plan ? 'vAMSYS flight' : 'No callsign yet')}</b>
        {airline && snapshot.lists?.airline?.name && <span className="fx-flight__airline">{snapshot.lists.airline.name}</span>}
        <span className="fx-flight__kind"><Icon name={kindIcons[kind]} />{kind === 'free' ? 'No network' : `${kindNames[kind]}${online ? ' on VATSIM' : ', offline'}`}</span>
        <div className="fx-more">
          <button type="button" className="wp-button wp-button--ghost wp-button--icon" aria-label="More" aria-haspopup="menu" aria-expanded={more} aria-controls="more"
            onClick={() => popups.toggle('more')}><Icon name="more" /></button>
          <div className="wp-menu" role="menu" id="more" hidden={!more}>
            <button type="button" className="wp-menu__item" role="menuitem"
              onClick={(e) => onRecord(e.currentTarget.closest('.fx-more')!.querySelector<HTMLElement>('[aria-controls="more"]')!)}><Icon name="stages" />Flight record</button>
            <button type="button" className="wp-menu__item" role="menuitem" onClick={onFlows}><Icon name="flows" />Change the start order in Flows</button>
          </div>
        </div>
      </div>
      <div className="fx-flight__body">
        <div className="fx-route" role="group" aria-label="Route">
          <Apt code={start.from ?? ''}><Unknown airline={airline} words="Not set" /></Apt>
          <div className="fx-route__leg"><span className="fx-route__line"><Icon name="plane" /></span></div>
          <Apt code={start.to ?? ''} to><Unknown airline={airline} words={kind === 'free' ? 'Anywhere' : 'Not set'} /></Apt>
        </div>
        {kind !== 'free' && (
          <>
            <div className="fx-flight__brief">
              <span>{[aircraft, off].filter(Boolean).join(', ') || none}</span>
              <button type="button" className="fx-quiet" aria-expanded={details} onClick={() => setDetails(!details)}>Details<Icon name={details ? 'chevron-up' : 'chevron-down'} /></button>
            </div>
            <dl className="fx-facts">
              <Value name="Aircraft" from={values?.registration?.value ? values.registration : values?.aircraftType} planned={!!plan} none={none}>{aircraft || null}</Value>
              <Value name="Departure" from={values?.departureTime} planned={!!plan} none={none}>{off}</Value>
              {!airline && !plan && <Value name="SimBrief profile">{flight.simBriefProfile ?? 'Default'}</Value>}
              {plan && (
                <>
                  <Value name="Level">{plan.initialAltitudeFt === null ? null : `FL${String(Math.round(plan.initialAltitudeFt / 100)).padStart(3, '0')}`}</Value>
                  <Value name="Passengers">{plan.paxCount}</Value>
                  <Value name="Alternate" none="None in the plan">{plan.alternate}</Value>
                </>
              )}
            </dl>
          </>
        )}
      </div>
      <PassEvents lines={lines} />
      {twin?.whole && <p className="fx-pass__twin">{twin.words}{twin.attribution && <small>{twin.attribution}</small>}</p>}
      {plan && (
        <p className="fx-source">From your plan, read {readTime(plan.pickedAt, snapshot.now)}.
          {planWait && !reading ? <span className="wp-read-line__wait" role="status">{planWait}</span> : <button type="button" className="fx-quiet" disabled={busy || reading} aria-busy={reading || undefined} onClick={() => post({ type: 'read' })}>{reading ? <Reading id="plan" inside /> : 'Read the plan again'}</button>}
        </p>
      )}
    </div>
  );
}

/* ---------- the steps ---------- */

const marks: Record<string, string> = { needs: 'hand', differs: 'mismatch', failed: 'failed' };

/** A step at work with no ask of its own. */
const workingWords: Record<string, string> = {
  all: 'Every step is done.',
  book: 'wayPoint is booking your flight on vAMSYS. Nothing to press.',
  plan: 'wayPoint is getting your plan. Nothing to press.',
  file: 'wayPoint is filing your plan on VATSIM. Nothing to press.',
  connect: 'wayPoint is connecting vPilot to VATSIM. Nothing to press.',
  record: 'wayPoint records the flight by itself.',
};

/** Where a report is offered: the step failed, or its ask did not get through. */
const wentWrong = ({ tone, item }: RunRow) =>
  tone === 'failed' || !!item?.ask && (!!item.ask.stalled || !!item.ask.canRetry || item.ask.window === 'stopped' || item.ask.window === 'limited');

function Step({ row, before, unfolded, onUnfold, ...props }: RunProps & { row: RunRow; before?: RunRow; unfolded: boolean; onUnfold: () => void }) {
  const isStart = row.key === 'start';
  const { open: report } = useContext(ReportContext);
  const wrong: AskAction[] = wentWrong(row) ? [{ words: 'Report a problem', icon: 'external', go: () => report('problem') }] : [];
  // A step that waits for the pilot behind another one comes back with a press; Start can be looked into at any time.
  // A changed app has its notice and no ask here: then Start is only looked into.
  const back = !row.open && row.state === 'needs' && (!isStart || !!row.item || runHalted(props.snapshot.flight!.starting));
  const folds = isStart && !row.open && !back;
  const open = row.open || (folds && unfolded);
  const press = folds ? onUnfold : back ? () => props.onFront(row.item?.id ?? null) : null;
  const tone = row.open || back ? row.tone : null;
  const inner = (
    <>
      <span className="fx-step__mark">
        {row.state === 'done' ? <Tick /> : row.state === 'limited' ? <Icon name="clock" /> : row.state === 'off' ? <Icon name="skipped" /> : row.tone ? <Icon name={marks[row.tone]} /> : row.mark}
      </span>
      <span>{row.title}</span>
      <span className="fx-step__word">{row.word}{folds && <Icon name={unfolded ? 'chevron-up' : 'chevron-down'} />}</span>
    </>
  );
  return (
    <li className="fx-step" data-row={row.key} data-state={row.state} data-open={open ? '' : undefined} data-tone={tone ?? undefined}
      data-after={before?.state} data-after-open={before && (before.open || (before.key === 'start' && unfolded)) ? '' : undefined} aria-current={row.open ? 'step' : undefined}>
      {press ? <button type="button" className="fx-step__row" aria-expanded={folds ? unfolded : undefined} onClick={press}>{inner}</button>
        : <div className="fx-step__row">{inner}</div>}
      {open && (
        <div className="fx-step__open">
          {isStart ? <StartBody looked={!row.open} item={row.item} wrong={wrong} {...props} />
            : row.item?.ask ? <AskBody key={row.item.id} item={row.item} wrong={wrong} {...props} /> : <Say>{(row.key === 'all' && props.snapshot.flight!.pegasusNotStarted) || workingWords[row.key]}</Say>}
        </div>
      )}
    </li>
  );
}

const Say = ({ reads, children }: { reads?: boolean; children: ReactNode }) => (children ? <Status reads={reads} className="fx-step__say">{children}</Status> : null);

/** An ask in its step: the bar's own line and presses, the filled one first. */
function AskBody({ item, wrong, snapshot, busy, lost, post, onCopy, onFront }: RunProps & { item: AskItem; wrong: AskAction[] }) {
  const ask = item.ask!;
  const says = usePlanAsk({ item, snapshot, busy, lost, post, onCopy, onBring: onFront });
  if (ask.countdown) {
    return (
      <>
        <Say>{[ask.line.replace(/ ?Press Stop.*$/, ''), `${item.title}.`].filter(Boolean).join(' ')}</Say>
        <div className="fx-step__do">{says.ring}<Filled action={{ ...says.actions[0], words: 'Stop the countdown' }} /></div>
      </>
    );
  }
  if (ask.differs) {
    const { said, then, here, there } = ask.differs;
    return (
      <>
        <Say>{said}</Say>
        <dl className="fx-compare">
          {[here, there].map((side) => <div key={side.name}><dt>{side.name}</dt><dd>{side.value || 'empty'}</dd></div>)}
        </dl>
        <p className="fx-step__say">{then}</p>
        <Presses says={says} wrong={wrong} />
      </>
    );
  }
  const line = withoutPress(String(says.line), says.actions.find((a) => a.primary)?.words);
  return (
    <>
      {/* The title is told only where it says more than the step's name does: it names the one of the programs. */}
      <Say reads={says.reads}>{[ask.stalled || ask.inRest || ask.anyway !== undefined ? `${item.title}.` : null, says.when, line].filter(Boolean).join(' ')}</Say>
      {says.remind && <p className="fx-step__note">{says.remind}</p>}
      {says.copies && <CopyList facts={says.copies.map(([name, value]) => [name, value, value])} onCopy={onCopy} />}
      <Presses says={says} wrong={wrong} />
    </>
  );
}

const Filled = ({ action: a }: { action: AskAction }) => (
  <button type="button" className="wp-button wp-button--primary wp-button--lg" disabled={a.disabled} onClick={a.go}>{a.icon && <Icon name={a.icon} />}{a.words}</button>
);

/** The one filled button, and everything else behind "Other ways"; a single other press stands by itself. */
function Presses({ says, wrong }: { says: AskProps; wrong: AskAction[] }) {
  const [values, setValues] = useState(false);
  const primary = says.actions.find((a) => a.primary);
  // The bar's first is the one that goes on without the step: here it is the last.
  const others = says.actions.filter((a) => a !== primary).reverse();
  const copy: AskAction[] = says.facts ? [{ words: values ? 'Hide the values' : 'Show the values to copy', icon: 'copy', go: () => setValues(!values) }] : [];
  const ways = [...(says.ways ?? []), ...others.slice(0, -1), ...copy, ...others.slice(-1)];
  // The report stands before the last one, which goes on without the step.
  const items = [...ways.slice(0, -1), ...wrong, ...ways.slice(-1)];
  if (!primary && items.length === 0) return null;
  return (
    <>
      <div className="fx-step__do">
        {primary && <Filled action={primary} />}
        <Ways items={items} className="fx-ways" />
      </div>
      {values && says.facts && <CopyList facts={says.facts.map(([name, shown, copied = shown]) => [name, shown, copied])} onCopy={says.onCopy!} />}
    </>
  );
}

/** Values the pilot types or pastes elsewhere: the whole row copies. One that isn't known has no press. */
function CopyList({ facts, onCopy }: { facts: [name: string, shown: string | null, copied: string | null][]; onCopy: (text: string) => void }) {
  return (
    <ul className="fx-copy-list" aria-label="Values to copy">
      {facts.map(([name, shown, copied]) => (
        <li key={name}>
          {copied === null ? <div className="fx-copy"><span>{name}</span><b>not on the plan</b></div> : (
            <button type="button" className="fx-copy" aria-label={`Copy ${name.toLowerCase()} ${copied}`} onClick={() => onCopy(copied)}>
              <span>{name}</span><b>{shown}</b><Icon name="copy" />
            </button>
          )}
        </li>
      ))}
    </ul>
  );
}

/* ---------- the apps, inside Start ---------- */

function StartBody({ looked, item, wrong, ...props }: RunProps & { item: AskItem | null; looked: boolean; wrong: AskAction[] }) {
  const { snapshot, busy, post } = props;
  const { starting: run, start } = snapshot.flight!;
  const says = run ? runSays(run, start?.scenario) : null;
  const notUp = (run?.tools ?? []).filter((t) => t.state === 'didntStart' && run!.missing.includes(t.id));
  const failed = notUp.filter((t) => t.why !== 'changed').map(startName);
  // Nothing is asked while the rest still starts; a changed file has its own notice.
  const told = [failed.length ? `${failed.join(' and ')} didn't start.` : null,
    ...notUp.filter((t) => t.why === 'changed').map((t) => `${startName(t)} changed. Answer its notice.`)].filter(Boolean).join(' ');
  // "Start the rest" says by itself what is missing, and so does the ask of one of them.
  const rest = !looked && (item?.id === 'startRest' || item?.ask?.inRest);
  // Looked into while another step is live: what will be, and no press.
  const line = rest ? null : looked && run?.held ? `Your apps start in this order once the flight is ${gateDone(start?.scenario)}.`
    : [run?.held ? null : told, says?.line].filter(Boolean).join(' ') || null;
  const press = looked ? null : says?.press;
  return (
    <>
      <Say>{line}</Say>
      {press && <div className="fx-step__do"><Filled action={{ words: press.words, disabled: busy, go: () => post({ type: press.type }) }} /><Ways items={wrong} className="fx-ways" /></div>}
      {!looked && !press && item?.ask && <AskBody key={item.id} item={item} wrong={wrong} {...props} />}
      {!looked && !press && item && !item.ask && (
        <>
          <Say>{item.title}. wayPoint keeps listening for it.</Say>
          <div className="fx-step__do"><Ways items={[...wrong, { words: 'Not this time', go: props.onDismissSim }]} className="fx-ways" /></div>
        </>
      )}
      {!looked && !press && !item && wrong.length > 0 && <div className="fx-step__do"><Ways items={wrong} className="fx-ways" /></div>}
      {run && <Apps snapshot={snapshot} />}
    </>
  );
}

const AppMark = ({ icon }: { icon: string }) => <span className="fx-apps__mark">{icon === 'ok' ? <Tick /> : <Icon name={icon} />}</span>;

/** The apps in their order: a mark, the name, and the state in words. */
function Apps({ snapshot }: { snapshot: Snapshot }) {
  const run = snapshot.flight!.starting!;
  const beside = besideSays(snapshot);
  const sim = simRow(snapshot);
  return (
    <ol className="fx-apps">
      {run.tools.map((t, i) => {
        const says = rowSays(run, i, sim);
        return (
          <li key={t.id}>
            {t.afterSim && !run.tools[i - 1]?.afterSim && <p className="fx-apps__cap">After MSFS is ready</p>}
            <div className="fx-apps__row" data-status={says.status}>
              <AppMark icon={says.icon} />
              <ToolTile id={t.id} {...(t.name ? { group: 'own', tint: 'slate' } : {})} size="sm" />
              <span>{startName(t)}</span>
              <span className="fx-apps__state">{says.words}</span>
            </div>
          </li>
        );
      })}
      {beside && (
        <li>
          <div className="fx-apps__row" data-status={beside.icon === 'ok' ? 'ok' : 'waiting'}>
            <AppMark icon={beside.icon} />
            <span className="wp-icon-tiles">{beside.ids.map((id) => <ToolTile key={id} id={id} size="sm" />)}</span>
            <span>{beside.names}</span><span className="fx-apps__state">{beside.words}</span>
          </div>
        </li>
      )}
    </ol>
  );
}

/* ---------- what comes after ---------- */

function Later({ items, open, onToggle, onBring }: { items: AskItem[]; open: boolean; onToggle: () => void; onBring: (id: string) => void }) {
  const mine = items.some((i) => !i.byWayPoint);
  return (
    <li className="fx-step" data-row="later" data-state="waiting" data-after-open="" data-open={open ? '' : undefined}>
      <button type="button" className="fx-step__row" aria-expanded={open} onClick={onToggle}>
        <span className="fx-step__mark">{items.length}</span>
        <span>{mine ? 'Later for you' : 'Later, by wayPoint'}</span>
        <span className="fx-step__word"><Icon name={open ? 'chevron-up' : 'chevron-down'} /></span>
      </button>
      {open && (
        <ul className="fx-step__open fx-later">
          {items.map((i) => (
            <li key={i.id}>
              <button type="button" className="fx-later__item" aria-label={`Bring forward: ${i.title}`} onClick={() => onBring(i.id)}>
                <ToolTile id={i.tool} icon={i.icon} tint={i.tint} size="sm" /><span>{i.title}</span>{i.byWayPoint && <small>by wayPoint</small>}
              </button>
            </li>
          ))}
        </ul>
      )}
    </li>
  );
}
