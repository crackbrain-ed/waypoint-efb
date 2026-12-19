import type { SetupPost } from '../answer.ts';
import type { SetupView, Snapshot } from '../state.ts';
import { toolOf } from '../tools.ts';
import { leftOpenReason } from '../viewModel.ts';
import { CloseButton } from './Modal.tsx';
import { NoTools, SwitchRow, TickRow } from './Rows.tsx';
import { YourApps } from './YourApps.tsx';

/** Everything wayPoint starts and closes: the pilot's apps, and the programs of the flows. */
export function AppsSheet({ view, snapshot, busy, looking, post, scan, onAdd, onClose }: {
  view: SetupView; snapshot: Snapshot; busy: boolean; looking: boolean; post: (...sent: SetupPost) => void; scan: () => void;
  onAdd: () => void; onClose: () => void;
}) {
  const { starting, closing } = view;
  // Why a tool was left open, on its own row.
  const left = new Map(snapshot.closing?.tools.filter((t) => t.state !== 'closing').map((t) => [t.id, leftOpenReason(t.why)]));
  return (
    <section className="wp-sheet" role="dialog" aria-modal="true" aria-labelledby="apps-title" data-open="">
      <div className="wp-sheet__head">
        <div><h2 className="wp-sheet__title" id="apps-title" tabIndex={-1}>Your apps</h2></div>
        <CloseButton label="Close your apps" onClose={onClose} />
      </div>
      <YourApps view={view} busy={busy} looking={looking} post={post} scan={scan} onAdd={onAdd} />
      <section className="wp-card wp-card--compact" aria-label="Starting your apps">
        <SwitchRow icon="play" title="Start my apps and MSFS" on={starting.on} busy={busy} toggle={(on) => post('starting', { on })} />
        {starting.on && starting.tools.map(({ id, start }) => (
          <TickRow key={id} id={id} label={`Start ${toolOf(id).name}`} checked={start} busy={busy}
            tick={(next) => post('starting/tool', { id, start: next })} />
        ))}
        {starting.on && starting.tools.length === 0 && <NoTools />}
      </section>
      <section className="wp-card wp-card--compact" aria-label="Closing your apps">
        <SwitchRow icon="plug" title="Close my apps when MSFS closes" on={closing.on} busy={busy} toggle={(on) => post('closing', { on })} />
        {closing.on && closing.tools.map(({ id, close }) => (
          <TickRow key={id} id={id} label={`Close ${toolOf(id).name}`} note={left.has(id) ? `Still open: ${left.get(id)}` : undefined}
            checked={close} busy={busy} tick={(next) => post('closing/tool', { id, close: next })} />
        ))}
        {closing.on && closing.tools.length === 0 && <NoTools />}
      </section>
    </section>
  );
}
