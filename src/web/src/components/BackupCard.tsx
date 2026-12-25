import { useCallback, useContext, useEffect, useState } from 'react';
import type { BackupView } from '../answer.ts';
import type { BackupNotice } from '../state.ts';
import { backupWhen, backupWords } from '../backupWords.ts';
import { BackupContext, useBackupPresses } from '../useBackup.ts';
import { Icon } from './Icon.tsx';
import { LockContext } from './LockButton.tsx';
import { wordsOf } from './PinFields.tsx';
import { SwitchRow } from './Rows.tsx';

function stands(view: BackupView): string {
  if (!view.last) return view.on ? 'The first copy is made after your next completed flight.' : 'No copy yet.';
  return `Last copy ${backupWhen(view.last)}, ${view.kept} kept.`;
}

/** Settings › Logbook: the switch, how the backups stand, and the folder. `notice` changes when the core says something new. */
export function BackupCard({ notice }: { notice?: BackupNotice | null }) {
  const calls = useContext(BackupContext);
  const onDevice = useContext(LockContext).here === 'device';
  const [view, setView] = useState<BackupView | null>(null);
  const [problem, setProblem] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const read = useCallback(() => calls.get().then(setView, (e) => setProblem(wordsOf(e))), [calls]);
  const said = view?.notice ?? null;
  const presses = useBackupPresses(said);
  // Also when a press has ended: a copy may be under way now.
  useEffect(() => { if (!presses.busy) void read(); }, [read, notice?.state, notice?.why, notice?.flight, presses.busy]);
  // While a copy is made, the page looks until it is.
  const making = view?.state === 'making';
  useEffect(() => {
    if (!making) return;
    const id = window.setInterval(() => void read(), 1000);
    return () => window.clearInterval(id);
  }, [making, read]);

  const press = async (call: () => Promise<BackupView>) => {
    setBusy(true);
    setProblem(null);
    try { setView(await call()); }
    catch (e) { setProblem(wordsOf(e)); }
    finally { setBusy(false); }
  };
  if (!view) return problem ? <section className="wp-card wp-card--compact" aria-label="Backup"><p className="wp-field__error" role="alert">{problem}</p></section> : null;
  const asks = said?.state === 'failed' || said?.state === 'damaged';
  const words = said && backupWords(said);
  return (
    <section className="wp-card wp-card--compact" aria-label="Backup">
      <SwitchRow icon="logbook" title="Back up after every completed flight" on={view.on} busy={busy || onDevice}
        toggle={(on) => void press(() => calls.turn(on))} note={onDevice ? `${stands(view)} Changed on the PC.` : stands(view)} />
      {view.upgrade && (
        <div className="wp-list-row">
          <span className="wp-list-row__lead"><span className="wp-icon-tile wp-icon-tile--sm" data-tint="slate"><Icon name="record" /></span></span>
          <span className="wp-list-row__main">
            <span className="wp-list-row__title">Copy from before an upgrade</span>
            <span className="wp-list-row__meta">Kept</span>
          </span>
          <span /><span className="wp-list-row__trail" />
        </div>
      )}
      {view.state !== 'idle' && (
        <p className="wp-inline-note" role="status"><Icon name="info" />
          {view.state === 'making' ? 'wayPoint is making a copy now.' : 'wayPoint makes the next copy once your flight has ended.'}
        </p>
      )}
      {words && view.state === 'idle' && (
        <div className="wp-list-row" data-part="notice">
          <span className="wp-list-row__lead"><span className="wp-icon-tile wp-icon-tile--sm" data-tint="slate"><Icon name="needs-you" /></span></span>
          <span className="wp-list-row__main">
            <span className="wp-list-row__title">{words.title}</span>
            <span className="wp-list-row__meta">{words.body}</span>
          </span>
          <span />
          <span className="wp-list-row__trail">
            {asks && !onDevice && (
              <button type="button" className="wp-button wp-button--sm" disabled={presses.busy} onClick={said?.state === 'failed' ? presses.again : presses.use}>
                {said?.state === 'failed' ? 'Try again' : 'Use it'}
              </button>
            )}
          </span>
        </div>
      )}
      <div className="wp-list-row">
        <span className="wp-list-row__lead"><span className="wp-icon-tile wp-icon-tile--sm" data-tint="slate"><Icon name="info" /></span></span>
        <span className="wp-list-row__main">
          <span className="wp-list-row__title">A backup holds the same as your logbook</span>
          <span className="wp-list-row__meta">It stays on this PC and is never sent.</span>
        </span>
        <span />
        <span className="wp-list-row__trail">
          {!onDevice && <button type="button" className="wp-button wp-button--ghost wp-button--sm" disabled={busy} onClick={() => void press(calls.folder)}>Open the folder</button>}
        </span>
      </div>
      {(problem ?? presses.refused) && <p className="wp-field__error" role="alert">{problem ?? presses.refused}</p>}
    </section>
  );
}
