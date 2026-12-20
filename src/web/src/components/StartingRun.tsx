import type { Snapshot, StartingTool } from '../state.ts';
import { ranBefore, runHalted, runSays, startName, upWords, waitWords } from '../startRun.ts';
import { toolOf } from '../tools.ts';
import { simComing } from '../viewModel.ts';
import { flowStates, toolWords } from './Header.tsx';
import { Icon } from './Icon.tsx';
import { ToolTile } from './ToolTile.tsx';

const looks: Record<StartingTool['state'] | 'loading' | 'notReady', { status: string; icon: string; words: string }> = {
  waiting: { status: 'waiting', icon: 'hourglass', words: 'Waiting' },
  starting: { status: 'starting', icon: 'loader', words: 'Starting' },
  running: { status: 'ok', icon: 'ok', words: 'Running' },
  wasRunning: { status: 'ok', icon: 'ok', words: 'Already running' },
  withSim: { status: 'waiting', icon: 'hourglass', words: 'Starts with the sim' },
  didntStart: { status: 'failed', icon: 'failed', words: "Didn't start" },
  cantTell: { status: 'waiting', icon: 'unknown', words: "Can't tell" },
  loading: { status: 'starting', icon: 'loader', words: 'Loading, not ready yet' },
  notReady: { status: 'waiting', icon: 'hourglass', words: 'Not ready' },
  left: { status: 'waiting', icon: 'stopped', words: 'Closed' },
};

/** These two start with the sim, by their own doing. */
const withSim = ['gsx', 'any2gsx'];

/** MSFS runs, for the page, once it lets wayPoint in, not when its program is seen; since it closed, its tile says so too. */
function simTile(snapshot: Snapshot, state: StartingTool['state']): keyof typeof looks {
  if (snapshot.flight!.starting!.sim === 'closed') return 'left';
  if (state !== 'running' && state !== 'wasRunning') return state;
  const coming = simComing(snapshot);
  return coming === 'notReady' || coming === 'loading' ? coming : state;
}

function tileLook(snapshot: Snapshot, t: StartingTool) {
  const state = t.id === 'msfs2024' ? simTile(snapshot, t.state) : t.state;
  return t.state === 'left' && !ranBefore(t) ? { ...looks.left, words: 'Not started' }
    : state === 'running' ? { ...looks.running, words: upWords(t) } : looks[state];
}

/** How far MSFS itself is, for its row on the ticket; null while its own state says it. */
export function simRow(snapshot: Snapshot): 'loading' | 'notReady' | 'closed' | null {
  const run = snapshot.flight!.starting!;
  if (run.sim === 'closed') return 'closed';
  const look = simTile(snapshot, run.tools.find((t) => t.id === 'msfs2024')?.state ?? 'waiting');
  return look === 'loading' || look === 'notReady' ? look : null;
}

/** GSX and Any2GSX, which start with the sim: one line for both. Null when the flow has neither. */
export function besideSays(snapshot: Snapshot): { ids: string[]; names: string; icon: string; words: string } | null {
  const beside = flowStates(snapshot).filter((t) => withSim.includes(t.id));
  if (beside.length === 0) return null;
  const state = beside.every((t) => t.state === 'running') ? { icon: 'ok', words: 'Running' }
    : beside.every((t) => t.state === 'withSim' || t.state === 'running') ? { icon: 'hourglass', words: 'Starts with the sim' }
      : beside.some((t) => t.state === 'notRunning') ? { icon: 'stopped', words: 'Not running' }
        : { icon: 'unknown', words: toolWords[beside.find((t) => t.state !== 'running' && t.state !== 'withSim')!.state] };
  return { ids: beside.map((t) => t.id), names: beside.map((t) => toolOf(t.id).name).join(', '), ...state };
}

/** The programs being started, in their order. It is on the page while something is still to come, or the run stands still. */
export function StartingRun({ snapshot, disabled, press }: { snapshot: Snapshot; disabled: boolean; press: (type: 'startAnyway') => void }) {
  const run = snapshot.flight!.starting!;
  const beside = besideSays(snapshot);
  const says = runSays(run, snapshot.flight!.start?.scenario);
  return (
    <section className="wp-run" aria-labelledby="run-title">
      <div className="wp-run__head">
        <h2 className="wp-run__title" id="run-title"><Icon name="flows" />{says?.title ? 'Start order' : 'Starting your apps'}</h2>
        {beside && <p className="wp-run__note">In flow order. wayPoint never starts GSX or Any2GSX.</p>}
      </div>
      {says && (
        <div className="wp-run__say" data-halted={runHalted(run) ? '' : undefined}>
          <p role="status"><Icon name={runHalted(run) ? 'needs-you' : says.title ? 'lock' : 'hourglass'} />{says.title ? <span><b>{says.title}</b>{says.line}</span> : says.line}</p>
          {says.press && (
            <button type="button" className="wp-button wp-button--sm" disabled={disabled} onClick={() => press(says.press!.type)}>{says.press.words}</button>
          )}
        </div>
      )}
      <ol className="wp-run__steps">
        {run.tools.map((t, i) => {
          const look = tileLook(snapshot, t);
          return (
            <li key={t.id} className="wp-run__step" data-status={look.status}>
              <ToolTile id={t.id} {...(t.name ? { group: 'own', tint: 'slate' } : {})} size="sm" starting={look.status === 'starting'}>
                {look.status === 'ok' && (
                  <span className="wp-tile-badge" data-status="ok">
                    <svg className="wp-tick" viewBox="0 0 24 24" aria-hidden="true"><path d="M5 12.5l4.5 4.5L19 7" pathLength="24" /></svg>
                  </span>
                )}
              </ToolTile>
              <span className="wp-run__text">
                <span className="wp-run__name">{startName(t)}</span>
                <span className="wp-run__state"><Icon name={look.icon} />{t.state === 'waiting' ? waitWords(run, i) : look.words}</span>
              </span>
            </li>
          );
        })}
        {beside && (
          <li className="wp-run__step" data-status="with-sim">
            <span className="wp-icon-tiles">
              {beside.ids.map((id) => <ToolTile key={id} id={id} size="sm" />)}
            </span>
            <span className="wp-run__text">
              <span className="wp-run__name">{beside.names}</span>
              <span className="wp-run__state"><Icon name={beside.icon} />{beside.words}</span>
            </span>
          </li>
        )}
      </ol>
    </section>
  );
}
