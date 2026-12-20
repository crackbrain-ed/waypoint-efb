import { useContext, useEffect, useLayoutEffect, useRef, useState } from 'react';
import { reportLink, reportText, reportWords, type ReportFact, type ReportKind } from '../report.ts';
import type { Snapshot } from '../state.ts';
import { useCountdown } from '../useClosing.ts';
import type { ReportCalls, ReportDraft } from '../useReport.ts';
import { ToastContext } from '../useToast.ts';
import { Line } from './Banner.tsx';
import { Icon } from './Icon.tsx';
import { CloseButton } from './Modal.tsx';
import { Reading } from './Reading.tsx';
import { Failed } from './RecoveryDialog.tsx';

const TOO_LONG = 'Too long for the link. The press copies the details; paste them into Details on GitHub.';
const BY_HAND = 'Too long for the link. Copy this and paste it into Details on GitHub.';

/** A fact that was taken out stays out when the sheet opens again; a log line is known by its words, as its number moves on. */
const keyOf = (fact: ReportFact) => (fact.name === 'Log' ? fact.text : fact.id);

function Field({ id, label, hint, rows, max, value, set }: {
  id: string; label: string; hint?: string; rows?: number; max: number; value: string; set: (value: string) => void;
}) {
  const field = {
    className: 'wp-input', id, value, maxLength: max, 'aria-describedby': hint && `${id}-hint`,
    onChange: (e: { target: { value: string } }) => set(e.target.value),
  };
  return (
    <div className="wp-field">
      <label className="wp-field__label" htmlFor={id}>{label}</label>
      {rows ? <textarea {...field} rows={rows} /> : <input {...field} type="text" autoComplete="off" />}
      {hint && <p className="wp-field__help" id={`${id}-hint`}>{hint}</p>}
    </div>
  );
}

/** What wayPoint adds, each with its own Remove. */
function Facts({ facts, removed, setRemoved }: { facts: ReportFact[] | 'reading' | 'unread'; removed: string[]; setRemoved: (next: string[]) => void }) {
  const box = useRef<HTMLElement>(null);
  // The row whose button was pressed and is gone: the focus goes to the one in its place, or to Put back.
  const gone = useRef<number | null>(null);
  useLayoutEffect(() => {
    if (gone.current === null) return;
    const buttons = box.current!.querySelectorAll('button');
    buttons[Math.min(gone.current, buttons.length - 1)]?.focus();
    gone.current = null;
  }, [removed]);
  const change = (next: string[], at: number) => {
    gone.current = at;
    setRemoved(next);
  };
  const kept = typeof facts === 'string' ? [] : facts.filter((f) => !removed.includes(keyOf(f)));
  return (
    <section className="wp-field" aria-label="Added for you" ref={box}>
      <h3 className="wp-field__label">Added for you</h3>
      {facts === 'reading' ? <Reading id="report" />
        : facts === 'unread' ? <p className="wp-field__help" role="status">wayPoint can't read its details now. You can still report.</p>
          : <p className="wp-field__help">Sent word for word. Remove what you don't want.</p>}
      {kept.length > 0 && (
        <div>
          {kept.map((fact, i) => (
            <div className="wp-list-row" key={fact.id}>
              <span className="wp-list-row__main">
                <span className="wp-list-row__title">{fact.name}</span>
                <span className="wp-list-row__meta wp-report__text">{fact.text}</span>
              </span>
              <span className="wp-list-row__trail">
                <button type="button" className="wp-button wp-button--ghost wp-button--sm" aria-label={`Remove ${fact.name}`}
                  onClick={() => change([...removed, keyOf(fact)], i)}>Remove</button>
              </span>
            </div>
          ))}
        </div>
      )}
      {typeof facts !== 'string' && kept.length < facts.length && (
        <div><button type="button" className="wp-button wp-button--sm" onClick={() => change([], 0)}>Put back</button></div>
      )}
    </section>
  );
}

/**
 * Report a problem, or suggest an improvement: what the pilot writes, what wayPoint adds, and the link that opens GitHub
 * filled in. wayPoint sends nothing: the pilot presses Submit there.
 */
export function ReportSheet({ kind, last, draft, onKeep, load, snapshot, lost, onClose }: {
  kind: ReportKind; last: boolean; draft: ReportDraft; onKeep: (draft: ReportDraft) => void; load: ReportCalls['facts'];
  snapshot: Snapshot | null; lost: boolean; onClose: (done: boolean) => void;
}) {
  const [typed, setTyped] = useState(draft);
  const [facts, setFacts] = useState<ReportFact[] | 'reading' | 'unread'>('reading');
  const [pressed, setPressed] = useState(false);
  const opening = useRef(false);
  const [copied, setCopied] = useState(false);
  const [refused, setRefused] = useState(false);
  // Counts the presses on Copy that the clipboard refused: each selects the text in the box.
  const [asked, setAsked] = useState(0);
  const showToast = useContext(ToastContext);
  const { countdown, refused: keepRefused } = useCountdown(snapshot, lost);
  const sheet = useRef<HTMLElement>(null);
  const title = useRef<HTMLHeadingElement>(null);
  const done = useRef<HTMLButtonElement>(null);
  const box = useRef<HTMLTextAreaElement>(null);

  // The page behind is inert while the sheet is open. After every render, as another page may have taken its place.
  useLayoutEffect(() => {
    const behind = [...sheet.current!.parentElement!.children].filter((e) => e !== sheet.current && !e.matches('.wp-dialog-backdrop, .wp-toast-viewport'));
    for (const e of behind) e.setAttribute('inert', '');
    return () => { for (const e of behind) e.removeAttribute('inert'); };
  });
  // The focus comes in, and goes back to what opened the sheet: to the menu's own button where it was in a menu.
  useLayoutEffect(() => {
    const from = document.activeElement as HTMLElement | null;
    title.current!.focus();
    return () => {
      const menu = from?.closest('[role="menu"]');
      const back = menu ? document.querySelector<HTMLElement>(`[aria-controls="${menu.id}"]`) : from;
      const to = back?.isConnected && back !== document.body ? back : document.querySelector<HTMLElement>('.wp-app [data-open] h2, .wp-app main h1');
      to?.focus();
    };
  }, []);

  useEffect(() => {
    let here = true;
    // After the press they would be sent without having been shown.
    load(kind, last).then((read) => { if (here && !opening.current) setFacts(read); }, () => { if (here) setFacts('unread'); });
    return () => { here = false; };
  }, [kind, last, load]);

  const set = (next: Partial<ReportDraft>) => {
    const now = { ...typed, ...next };
    setTyped(now);
    onKeep(now);
  };

  const kept = typeof facts === 'string' ? [] : facts.filter((f) => !typed.removed.includes(keyOf(f)));
  const { href, copies } = reportLink(kind, typed, kept);
  const text = reportText(kind, typed, kept);
  const ready = !!typed.title.trim() && !!typed.what.trim();
  // A phone on the home network has no clipboard.
  const byHand = refused || !navigator.clipboard;

  useEffect(() => { if (pressed) done.current?.focus(); }, [pressed]);
  useEffect(() => {
    if (asked === 0) return;
    box.current?.focus();
    box.current?.select();
  }, [asked]);

  const copy = async () => {
    try {
      await navigator.clipboard.writeText(text);
      setRefused(false);
      return true;
    } catch {
      setRefused(true);
      return false;
    }
  };
  const pressCopy = async () => {
    if (await copy()) showToast({ title: 'Copied', body: '', icon: 'ok' });
    else setAsked((n) => n + 1);
  };
  const opened = () => {
    opening.current = true;
    setPressed(true);
    if (copies) void copy().then(setCopied);
  };

  return (
    <>
      <div className="wp-dialog-backdrop" onClick={() => onClose(false)} />
      <section className="wp-sheet wp-sheet--wide" role="dialog" aria-modal="true" aria-labelledby="report-title" data-open="" tabIndex={-1} ref={sheet}
        onKeyDown={(e) => {
          if (e.key === 'Escape') onClose(false);
          // The page behind has its own keys for its own sheets and dialogs.
          if (e.key === 'Escape' || e.key === 'Tab') e.stopPropagation();
        }}>
        <div className="wp-sheet__head">
          <div><h2 className="wp-sheet__title" id="report-title" tabIndex={-1} ref={title}>{reportWords[kind].heading}</h2></div>
          <CloseButton label="Close the report" onClose={() => onClose(false)} />
        </div>
        {countdown && <Line banner={countdown} className="wp-banner" />}
        <Failed error={keepRefused} />
        {pressed ? (
          <div role="status">
            <p>GitHub opened in your browser. Press Submit there.{copied && ' The details are copied. Paste them into Details.'}</p>
            <p>Nothing there? Copy the details and paste them.</p>
          </div>
        ) : (
          <>
            <Field id="report-title-in" label="Title" hint="In a few words" max={100} value={typed.title} set={(value) => set({ title: value })} />
            <Field id="report-what" label={reportWords[kind].what} rows={5} max={1000} value={typed.what} set={(what) => set({ what })} />
            {kind === 'problem' && <Field id="report-did" label="What you did before" hint="Optional" rows={3} max={600} value={typed.did} set={(did) => set({ did })} />}
            <Facts facts={facts} removed={typed.removed} setRemoved={(removed) => set({ removed })} />
            <p className="wp-inline-note"><Icon name="info" /><span>You need a GitHub account. Issues are public: anyone can read them.</span></p>
            <p className="wp-inline-note"><Icon name="info" /><span>A screenshot helps. Drag it into GitHub's page yourself, and check it shows nothing private.</span></p>
          </>
        )}
        {copies && (byHand || !pressed) && <p className="wp-inline-note" data-tone="info" role="status"><Icon name="info" /><span>{byHand ? BY_HAND : TOO_LONG}</span></p>}
        {(refused || (copies && byHand)) && (
          <div className="wp-field">
            <label className="wp-field__label" htmlFor="report-copy">Select all of it and copy.</label>
            <textarea className="wp-input" id="report-copy" readOnly rows={6} value={text} ref={box} />
          </div>
        )}
        <div className="wp-sheet__actions">
          {pressed && <button type="button" className="wp-button wp-button--primary" ref={done} onClick={() => onClose(true)}>Done</button>}
          {/* The same element before and after the press: the browser is still following it as the sheet is drawn anew. */}
          {ready ? (
            <a className={pressed ? 'wp-button' : 'wp-button wp-button--primary'} key="link" href={href} target="_blank" rel="noreferrer" onClick={opened}>
              <Icon name="external" />{pressed ? 'Open again' : 'Open on GitHub'}
            </a>
          ) : <button type="button" className="wp-button wp-button--primary" disabled><Icon name="external" />Open on GitHub</button>}
          <button type="button" className="wp-button wp-button--ghost" onClick={() => void pressCopy()}>Copy the details</button>
        </div>
      </section>
    </>
  );
}
