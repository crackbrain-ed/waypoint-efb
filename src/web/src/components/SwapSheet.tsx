import type { SetupView } from '../state.ts';
import { roleOf, toolOf } from '../tools.ts';
import { CloseButton } from './Modal.tsx';
import { ToolTile } from './ToolTile.tsx';

/** The weather programs found on this PC: one of them does the job, or none. */
export function SwapSheet({ view, busy, swap, onClose }: { view: SetupView; busy: boolean; swap: (to: string) => void; onClose: () => void }) {
  const weather = view.apps?.groups.find((g) => g.id === 'weather')?.apps.filter((a) => a.state !== 'missing') ?? [];
  const sky = view.starting.on && view.starting.tools.some((t) => roleOf(t.id) === 'weather' && t.start);
  return (
    <section className="wp-sheet" role="dialog" aria-modal="true" aria-labelledby="swap-title" data-open="">
      <div className="wp-sheet__head">
        <div>
          <h2 className="wp-sheet__title" id="swap-title" tabIndex={-1}>Weather program</h2>
          <p className="wp-sheet__sub">wayPoint starts the one you pick; the others are switched off.</p>
        </div>
        <CloseButton label="Close weather program" onClose={onClose} />
      </div>
      <div className="wp-card wp-card--compact">
        {weather.map((app) => {
          const on = app.tool ? sky : app.on;
          return (
            <div className="wp-list-row" key={app.id}>
              <span className="wp-list-row__lead">
                {app.tool ? <ToolTile id={app.id} size="sm" /> : <ToolTile id={app.id} group="weather" tint="slate" size="sm" />}
              </span>
              <span className="wp-list-row__main">
                <span className="wp-list-row__title">{app.tool ? toolOf(app.id).name : app.name}</span>
                <span className="wp-list-row__meta">{on ? 'In use' : 'Not in use'}</span>
              </span>
              <span />
              <span className="wp-list-row__trail">
                <button type="button" className="wp-button wp-button--sm" aria-label={`Use ${app.name}`} aria-pressed={on} disabled={busy}
                  onClick={() => swap(app.id)}>Use</button>
              </span>
            </div>
          );
        })}
        <button type="button" className="wp-button wp-button--ghost wp-button--sm" disabled={busy} onClick={() => swap('none')}>Start none</button>
      </div>
    </section>
  );
}
