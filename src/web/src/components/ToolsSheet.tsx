import type { Snapshot } from '../state.ts';
import { toolOf } from '../tools.ts';
import { formatTime, hasPlan, navFoot, recorderLine, simNotLinkedYet, waitingForFlight } from '../viewModel.ts';
import { flowStates, isUp, startHeadline, toolRows, toolWords } from './Header.tsx';
import { Icon } from './Icon.tsx';
import { ToolTile } from './ToolTile.tsx';
import { CloseButton } from './Modal.tsx';
import { Line } from './Banner.tsx';
import { Failed, type Closing } from './RecoveryDialog.tsx';

export function StatusRow({ tool, status, tint, icon, name, stateIcon, state, starting }: {
  /** Set on a tool's own row. */
  tool?: string; status: string; tint?: string; icon: string; name: string; stateIcon: string; state: string;
  /** The tool is being started: its tile breathes. */
  starting?: boolean;
}) {
  return (
    <li className="wp-status-row wp-status-row--dense" data-status={status}>
      {tool ? (
        <ToolTile id={tool} icon={icon} tint={tint} size="sm" starting={starting}>
          {status === 'ok' && (
            <span className="wp-tile-badge" data-status="ok">
              <svg className="wp-tick" viewBox="0 0 24 24" aria-hidden="true"><path d="M5 12.5l4.5 4.5L19 7" pathLength="24" /></svg>
            </span>
          )}
        </ToolTile>
      ) : <span className="wp-icon-tile wp-icon-tile--sm" data-tint={tint}><Icon name={icon} /></span>}
      <span className="wp-status-row__text">
        <span className="wp-status-row__name">{name}</span>
        <span className="wp-status-row__state"><Icon name={stateIcon} />{state}</span>
      </span>
    </li>
  );
}

const looks = {
  running: { status: 'ok', icon: 'ok' }, planRead: { status: 'ok', icon: 'ok' }, notRunning: { status: 'idle', icon: 'stopped' },
  cantTell: { status: 'idle', icon: 'unknown' }, noPlan: { status: 'idle', icon: 'hourglass' },
  starting: { status: 'running', icon: 'loader' }, waiting: { status: 'idle', icon: 'hourglass' }, wasRunning: { status: 'ok', icon: 'ok' },
  didntStart: { status: 'failed', icon: 'failed' }, withSim: { status: 'idle', icon: 'hourglass' },
  loading: { status: 'running', icon: 'loader' }, notReady: { status: 'idle', icon: 'hourglass' },
};

function ToolRow({ tool: t }: { tool: ReturnType<typeof toolRows>[number] }) {
  const tool = toolOf(t.id);
  const look = looks[t.state];
  return <StatusRow tool={t.id} status={look.status} tint={tool.tint} icon={tool.icon} name={tool.name} stateIcon={look.icon} state={toolWords[t.state]} starting={t.state === 'starting' || t.state === 'loading'} />;
}

/** The recorder failing is never red. */
function recorderRow(s: Snapshot) {
  const interruption = s.flight?.interruption;
  if (recorderLine(s) === 'Not saving') return { status: 'needs-you', stateIcon: 'needs-you', state: 'Not saving' };
  if (s.recorder.state === 'recording') return { status: 'ok', stateIcon: 'ok', state: recorderLine(s) ?? 'Tracking' };
  if (interruption) return { status: 'idle', stateIcon: 'paused', state: `Kept, up to ${formatTime(interruption.at)}` };
  if (s.recorder.state === 'waiting') return { status: 'idle', stateIcon: 'hourglass', state: 'Waiting' };
  return s.flight?.status === 'completed'
    ? { status: 'idle', stateIcon: 'ok', state: 'Saved' }
    : { status: 'idle', stateIcon: 'hourglass', state: 'Waiting' };
}

/** Since when the flight is tracked and when that ends; before it, when it begins. */
function trackingNote(s: Snapshot): string | null {
  const stops = 'It stops when you are parked with engines off.';
  const { flight, recorder } = s;
  if (recorder.state === 'failed') return null;
  if (flight?.interruption) return flight.interruption.recordingSince ? `Again since ${formatTime(flight.interruption.recordingSince)}. ${stops}` : null;
  if (!flight || flight.status === 'completed' || !flight.active) return 'wayPoint tracks from engine start.';
  return recorder.state === 'recording' ? `Since ${formatTime(flight.startedAt)}. ${stops}` : null;
}

/** The tool rack: a column that is hidden by the design until the tool strip opens it as a sheet. */
export function ToolsSheet({ snapshot, open, onClose, countdown, refused }: {
  snapshot: Snapshot; open: boolean; onClose: () => void;
} & Closing) {
  const foot = navFoot(snapshot);
  const note = trackingNote(snapshot);
  const flow = hasPlan(snapshot.flight?.start?.scenario) ? flowStates(snapshot) : null;
  // A flight without a plan has the sim's row only, and beside it what wayPoint starts for it.
  const run = flow ? null : snapshot.flight?.starting;
  const started = run ? snapshot.tools.filter((t) => t.id !== 'msfs2024' && run.tools.some((r) => r.id === t.id)) : [];
  const sim = run && snapshot.sim.state === 'off'
    ? toolRows(snapshot).find((t) => t.id === 'msfs2024' && ['starting', 'waiting', 'running', 'wasRunning', 'didntStart', 'loading', 'notReady'].includes(t.state)) : undefined;
  const meta = startHeadline(snapshot) ?? (flow
    ? (flow.every((s) => isUp(s.state)) ? 'All running' : 'Not all running')
    : snapshot.sim.state === 'noData' && !waitingForFlight(snapshot) ? `1 stale since ${formatTime(snapshot.sim.since)}`
    : (snapshot.sim.state === 'off' && !simNotLinkedYet(snapshot)) || snapshot.recorder.state === 'failed' ? 'Not all running' : 'The sim only');
  return (
    <aside className="wp-app__side" aria-label="Apps" data-open={open ? '' : undefined}
      role={open ? 'dialog' : undefined} aria-modal={open ? true : undefined} aria-labelledby={open ? 'tools-title' : undefined}>
      <div className="wp-app__sheet-head">
        <h2 className="wp-app__sheet-title" id="tools-title" tabIndex={-1}>Apps</h2>
        <CloseButton label="Close tools" onClose={onClose} />
      </div>
      {/* The banner is behind the sheet: "Keep them open" is drawn here too. The sheet is always rendered, so only while open. */}
      {open && countdown && <Line banner={countdown} className="wp-banner" />}
      {open && <Failed error={refused} />}
      <section className="wp-tool-rack" aria-labelledby="rack-title">
        <div className="wp-tool-rack__head">
          <h2 className="wp-tool-rack__title" id="rack-title">Apps</h2>
          <span className="wp-tool-rack__meta">{meta}</span>
        </div>
        <ul className="wp-status-list">
          {flow ? flow.map((t) => <ToolRow key={t.id} tool={t} />) : (
            <>
              {started.map((t) => <ToolRow key={t.id} tool={t} />)}
              {sim ? <ToolRow tool={sim} />
                : <StatusRow tool="msfs2024" status={foot.status} tint="slate" icon="sim" name={foot.name} stateIcon={foot.icon} state={foot.state} />}
            </>
          )}
        </ul>
        <div className="wp-tool-rack__foot">
          <ul className="wp-status-list">
            <StatusRow icon="record" name="Flight tracking" {...recorderRow(snapshot)} />
          </ul>
          {note && <p className="ol-apps__note">{note}</p>}
        </div>
      </section>
    </aside>
  );
}
