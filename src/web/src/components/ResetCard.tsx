import { useCallback, useContext, useEffect, useState } from 'react';
import { resetCalls, type ResetCalls, type ResetOutline, type ResetView } from '../answer.ts';
import { Icon } from './Icon.tsx';
import { LockContext } from './LockButton.tsx';
import { Dialog } from './Modal.tsx';
import { wordsOf } from './PinFields.tsx';

type Kind = 'settings' | 'everything';
const titles: Record<Kind, string> = { settings: 'Reset settings', everything: 'Erase everything' };

/** The confirm sheet: what goes, what stays, what is never touched; a copy first; the word for Erase everything. */
export function ResetSheet({ kind, view, calls, onClose }: { kind: Kind; view: ResetView; calls: ResetCalls; onClose: () => void }) {
  const outline: ResetOutline = view[kind];
  const [copy, setCopy] = useState(false);
  const [word, setWord] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [restarting, setRestarting] = useState(false);
  const erase = kind === 'everything';
  const ready = view.allowed && !busy && !restarting && (!erase || word.trim().toLowerCase() === view.eraseWord);
  const go = async () => {
    setBusy(true);
    setError(null);
    try {
      await calls.reset(kind, word, copy);
      setRestarting(true);
    } catch (e) {
      setError(wordsOf(e));
    } finally {
      setBusy(false);
    }
  };
  return (
    <Dialog title={`${titles[kind]}?`}>
      <div className="wp-dialog__body wp-reset">
        <p>{erase
          ? 'wayPoint deletes everything it keeps on this PC and starts again at its first-run setup.'
          : 'wayPoint goes back to its first start and opens the first-run setup. Your flights stay.'}</p>
        <h3 className="wp-reset__head">Goes</h3>
        <ul className="wp-limits wp-reset__list" data-part="goes">
          {outline.goes.map((line) => <li key={line}><Icon name="trash" /><span>{line}</span></li>)}
        </ul>
        {outline.stays.length > 0 && (
          <>
            <h3 className="wp-reset__head">Stays</h3>
            <ul className="wp-limits wp-reset__list" data-part="stays">
              {outline.stays.map((line) => <li key={line}><Icon name="record" /><span>{line}</span></li>)}
            </ul>
          </>
        )}
        <h3 className="wp-reset__head">Never touched</h3>
        <ul className="wp-limits wp-reset__list" data-part="untouched">
          {outline.untouched.map((line) => <li key={line}><Icon name="info" /><span>{line}</span></li>)}
        </ul>
        <label className="wp-choice wp-reset__copy">
          <button type="button" className="wp-checkbox" role="checkbox" aria-checked={copy} aria-labelledby="reset-copy" disabled={busy || restarting}
            onClick={() => setCopy(!copy)}>
            <Icon name="check" className="wp-checkbox__check" /><Icon name="minus" className="wp-checkbox__mixed" />
          </button>
          <span className="wp-choice__label" id="reset-copy">Save a copy first<small className="wp-reset__hint">A zip of wayPoint's data folder, in a place you choose. Window sign-ins and the logbook's backups are left out.</small></span>
        </label>
        {erase && (
          <div className="wp-field">
            <label className="wp-field__label" htmlFor="reset-word">Type <b>{view.eraseWord}</b> to confirm</label>
            <input className="wp-input" id="reset-word" type="text" autoComplete="off" spellCheck={false} value={word} disabled={busy || restarting}
              onChange={(e) => setWord(e.target.value)} onKeyDown={(e) => { if (e.key === 'Enter' && ready) void go(); }} />
          </div>
        )}
        {!view.allowed && view.reason && <p className="wp-field__error">{view.reason}</p>}
        {error && <p className="wp-field__error" role="alert">{error}</p>}
        {restarting && <p className="wp-reset__restart" role="status"><Icon name="refresh" />wayPoint is restarting into its first-run setup…</p>}
      </div>
      <div className="wp-dialog__actions">
        <button type="button" className="wp-button" disabled={busy || restarting} onClick={onClose}>Keep everything</button>
        <button type="button" className={erase ? 'wp-button wp-button--danger' : 'wp-button wp-button--primary'} disabled={!ready}
          onClick={() => void go()}>{titles[kind]}</button>
      </div>
    </Dialog>
  );
}

/** Settings › Reset wayPoint. Off during a flight, with the reason; on a phone it says it is done on the PC. */
export function ResetCard({ calls = resetCalls }: { calls?: ResetCalls }) {
  const { here } = useContext(LockContext);
  const onDevice = here === 'device';
  const [view, setView] = useState<ResetView | null>(null);
  const [problem, setProblem] = useState<string | null>(null);
  const [open, setOpen] = useState<Kind | null>(null);
  const read = useCallback(() => calls.get().then(setView, (e) => setProblem(wordsOf(e))), [calls]);
  useEffect(() => { if (!onDevice) void read(); }, [read, onDevice]);
  const row = (kind: Kind, icon: string, meta: string) => (
    <div className="wp-list-row">
      <span className="wp-list-row__lead"><span className="wp-icon-tile wp-icon-tile--sm" data-tint="slate"><Icon name={icon} /></span></span>
      <span className="wp-list-row__main">
        <span className="wp-list-row__title">{titles[kind]}</span>
        <span className="wp-list-row__meta">{meta}</span>
      </span>
      <span />
      <span className="wp-list-row__trail">
        <button type="button" className={kind === 'everything' ? 'wp-button wp-button--danger wp-button--sm' : 'wp-button wp-button--sm'}
          disabled={onDevice || !view?.allowed} onClick={() => { void read(); setOpen(kind); }}>{titles[kind]}</button>
      </span>
    </div>
  );
  return (
    <section className="wp-card wp-card--compact wp-reset-card" aria-labelledby="reset-title">
      <div className="wp-card__header"><h2 className="wp-card__title" id="reset-title">Reset wayPoint</h2></div>
      {row('settings', 'undo', 'Back to the first start: settings, flows, accounts and sign-ins go. The logbook stays.')}
      {row('everything', 'trash', 'The same, plus the logbook, its backups, recorded flights and logs.')}
      <p className="wp-inline-note"><Icon name="info" />
        {onDevice ? 'wayPoint is reset on the PC.' : view && !view.allowed && view.reason ? view.reason
          : 'Nothing on vAMSYS, SimBrief or VATSIM is cancelled. The sim, your tools and the vPilot plugin stay.'}
      </p>
      {problem && <p className="wp-field__error">{problem}</p>}
      {open && view && <ResetSheet kind={open} view={view} calls={calls} onClose={() => setOpen(null)} />}
    </section>
  );
}
