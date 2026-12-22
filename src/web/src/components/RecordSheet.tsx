import { screenStage } from '../flightScreen.ts';
import type { Interruption, PlanAsk, Snapshot, StageId } from '../state.ts';
import { onStandAsks } from '../asks.ts';
import { formatTime, scenarioName, stageRail, type RailEntry } from '../viewModel.ts';
import { Icon } from './Icon.tsx';
import { CloseButton } from './Modal.tsx';
import { Line } from './Banner.tsx';
import { Failed, type Closing } from './RecoveryDialog.tsx';

const causes = { simClosed: 'MSFS stopped', coreRestart: 'wayPoint was closed', flightReplaced: 'the flight changed' };

function Ask({ ask }: { ask: PlanAsk }) {
  const closed = ask.state === 'seen' || ask.state === 'done' || ask.state === 'skipped';
  // The check is the word "done": beside it only the time; a screen reader hears "Done" from the mark.
  const said = ask.state === 'skipped' ? 'Skipped' : ask.state === 'seen' ? `Seen by wayPoint: ${ask.fact ?? ''}` : ask.state === 'done' ? null : 'Waiting';
  const fact = [said, ask.closedAt && formatTime(ask.closedAt)].filter(Boolean).join(' · ');
  return (
    <li className="wp-stage wp-stage--sub wp-stage--ask" data-state={closed ? 'done' : 'upcoming'} data-ask={closed ? ask.state : undefined}>
      <div className="wp-stage__row">
        <span className="wp-stage__marker"><Icon name={closed ? (ask.state === 'skipped' ? 'skipped' : 'ok') : 'hand'} />{ask.state === 'done' && <span className="wp-visually-hidden">Done</span>}</span>
        <span className="wp-stage__text">
          <span className="wp-stage__name">Ask · {ask.title}</span>
          {fact && <span className="wp-stage__fact">{fact}</span>}
        </span>
      </div>
    </li>
  );
}

function Stage({ entry, lost, asks = [] }: { entry: RailEntry; lost: Interruption | null; asks?: PlanAsk[] }) {
  const debrief = entry.icon === 'stage-debrief';
  return (
    <li className={entry.state === 'gap' ? 'wp-stage wp-stage--gap' : 'wp-stage'}
      data-state={entry.state === 'gap' ? undefined : entry.state} aria-current={entry.state === 'current' ? 'step' : undefined}>
      <div className="wp-stage__row">
        <span className="wp-stage__marker"><Icon name={entry.icon} /></span>
        <span className="wp-stage__text">
          <span className="wp-stage__name">{entry.name}</span>
          {entry.fact && !debrief && <span className="wp-stage__fact">{entry.fact}</span>}
        </span>
        {entry.state === 'current' && <span className="wp-stage__trail"><span className="wp-badge">Now</span></span>}
      </div>
      {asks.length > 0 && !lost && <ol className="wp-stage__subs">{asks.map((ask) => <Ask ask={ask} key={ask.id} />)}</ol>}
      {lost && (
        <ol className="wp-stage__subs">
          <Stage lost={null} entry={{
            id: entry.id, name: 'Not recorded', icon: 'gap', state: 'current', fact: `Since ${formatTime(lost.at)} · ${causes[lost.cause]}`,
          }} />
        </ol>
      )}
    </li>
  );
}

export function RecordSheet({ snapshot, open, onClose, countdown, refused }: {
  snapshot: Snapshot; open: boolean; onClose: () => void;
} & Closing) {
  const interruption = snapshot.flight?.interruption ?? null;
  const stage = screenStage(snapshot);
  // While the flight is interrupted nothing but the gap is current.
  const current = interruption || stage === 'unknown' || stage === 'resume' ? null : stage;
  // After Prepare there is nothing ahead to list without a plan: only what was flown.
  const flownOnly = !snapshot.flight?.plan && !interruption && current !== null && current !== 'prepare';
  const rail = stageRail(snapshot, current).filter((entry) => !flownOnly || entry.state !== 'upcoming');
  const start = snapshot.flight?.start;
  const plan = snapshot.flight?.plan ?? null;
  // What the plan says is ahead of each stage that hasn't happened.
  const planned: Partial<Record<StageId, [string, string | null]>> = plan ? {
    taxiOut: ['Off blocks', plan.times.offBlocks], climb: ['Take-off', plan.times.takeOff], cruise: ['Top of climb', plan.times.topOfClimb],
    descent: ['Top of descent', plan.times.topOfDescent], taxiIn: ['Landing', plan.times.landing], onStand: ['On blocks', plan.times.onBlocks],
  } : {};
  const withPlan = (entry: RailEntry): RailEntry => {
    const at = planned[entry.id];
    return entry.state === 'upcoming' && at?.[1] ? { ...entry, fact: `${at[0]}, plan ${formatTime(at[1])}` } : entry;
  };
  // The disconnect ask is the stand's; the rest are Prepare's, listed while it is.
  const asksUnder = (id: StageId) => (id === 'onStand' ? snapshot.flight?.asks?.filter((a) => onStandAsks.includes(a.id))
    : id === 'prepare' && current === 'prepare' ? snapshot.flight?.asks?.filter((a) => !onStandAsks.includes(a.id)) : undefined);
  const name = start ? scenarioName(start.scenario) : '';
  const sub = start
    ? plan ? [plan.callsign, `${plan.from} to ${plan.to}`].filter(Boolean).join(' · ')
      : current === 'prepare' ? start.from ? `${name}, from ${start.from}` : name : `${name} · in order`
    : `${snapshot.source === 'replay' ? 'Example flight' : 'Recorded by itself'} · in order`;
  return (
    <section className="wp-sheet" role="dialog" aria-modal="true" aria-labelledby="record-title" data-open={open ? '' : undefined} hidden={!open}>
      <div className="wp-sheet__head">
        <div>
          <h2 className="wp-sheet__title" id="record-title" tabIndex={-1}>Flight record</h2>
          <p className="wp-sheet__sub">{sub}</p>
        </div>
        <CloseButton label="Close flight record" onClose={onClose} />
      </div>
      {open && countdown && <Line banner={countdown} className="wp-banner" />}
      {open && <Failed error={refused} />}
      <nav className="wp-stage-rail" aria-label="Flight record, in order">
        <ol className="wp-stage-rail__list">
          {rail.map((entry) => (
            <Stage entry={withPlan(entry)} lost={interruption?.stageBefore === entry.id ? interruption : null} key={entry.id}
              asks={asksUnder(entry.id)} />
          ))}
          {!flownOnly && <Stage lost={null} entry={{ id: 'onStand', name: 'Debrief', icon: 'stage-debrief', state: 'upcoming', fact: null }} key="debrief" />}
        </ol>
      </nav>
    </section>
  );
}
