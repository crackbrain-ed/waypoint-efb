import { useContext, useLayoutEffect, useRef, useState, type ReactNode } from 'react';
import { post, type CoreError } from '../answer.ts';
import { askWith, NOT_NOW, type PcPage } from '../onThePc.ts';
import type { ReportKind } from '../report.ts';
import { ToastContext } from '../useToast.ts';

/** Has a page opened in the PC's browser, after the question, and says how it went. */
export function useOpenPage() {
  const showToast = useContext(ToastContext);
  return ([name, id]: PcPage) => post('/api/pc/open', { name, id }).then(
    () => showToast({ title: "Opened on your PC's screen.", body: '' }),
    (e: CoreError) => { if (e.code !== NOT_NOW) showToast({ title: e.message, body: '', icon: 'needs-you' }); },
  );
}

/** What is a link in today's page. */
export function PcLink({ page, className = 'wp-button wp-button--ghost wp-button--sm tablet-link', children }: { page: PcPage; className?: string; children: ReactNode }) {
  const open = useOpenPage();
  return <button type="button" className={className} data-pc={page[0]} onClick={() => void open(page)}>{children}</button>;
}

/** A dialog over everything, an open sheet or dialog too. The rest is inert while it is there, and gets the focus back. */
function Over({ id, title, children }: { id: string; title: string; children: ReactNode }) {
  const box = useRef<HTMLDivElement>(null);
  const heading = useRef<HTMLHeadingElement>(null);
  useLayoutEffect(() => {
    const from = document.activeElement as HTMLElement | null;
    const behind = [...box.current!.parentElement!.children].filter((e) => e !== box.current && !e.matches('.wp-toast-viewport') && !e.hasAttribute('inert'));
    for (const e of behind) e.setAttribute('inert', '');
    heading.current!.focus();
    return () => {
      for (const e of behind) e.removeAttribute('inert');
      if (from?.isConnected) from.focus();
    };
  }, []);
  return (
    // The page behind has its own keys for its own sheets and dialogs.
    <div className="tablet-over" ref={box} onKeyDown={(e) => { if (e.key === 'Escape' || e.key === 'Tab') e.stopPropagation(); }}>
      <div className="wp-dialog-backdrop" />
      <div className="wp-dialog" data-open="" role="dialog" aria-modal="true" aria-labelledby={id}>
        <header className="wp-dialog__header"><h2 className="wp-dialog__title" id={id} tabIndex={-1} ref={heading}>{title}</h2></header>
        {children}
      </div>
    </div>
  );
}

/** The first step before anything opens on the PC. When it goes away unanswered, as the page locks, nothing opens. */
function Question() {
  const [answer, setAnswer] = useState<((yes: boolean) => void) | null>(null);
  const waiting = useRef<((yes: boolean) => void) | null>(null);
  const say = (yes: boolean) => {
    waiting.current?.(yes);
    waiting.current = null;
    setAnswer(null);
  };
  useLayoutEffect(() => {
    const gone = askWith(() => new Promise<boolean>((ok) => {
      // One question at a time: the newest press is the one that is asked about.
      waiting.current?.(false);
      waiting.current = ok;
      setAnswer(() => ok);
    }));
    return () => {
      gone();
      waiting.current?.(false);
      waiting.current = null;
    };
  }, []);
  return answer && (
    <Over id="pc-question" title="Open on the PC?">
      <div className="wp-dialog__body"><p>This opens on your PC's screen. It can cover the sim.</p></div>
      <div className="wp-dialog__actions">
        <button type="button" className="wp-button" onClick={() => say(false)}>Not now</button>
        <button type="button" className="wp-button wp-button--primary" onClick={() => say(true)}>Open on the PC</button>
      </div>
    </Over>
  );
}

/**
 * Report a problem or an idea, from the tablet: the empty form on GitHub, in the PC's browser. Nothing is typed here, as no
 * text can go along with the press.
 */
function Report({ kind, onClose }: { kind: ReportKind; onClose: () => void }) {
  return (
    <Over id="pc-report" title={kind === 'problem' ? 'Report a problem' : 'Suggest an improvement'}>
      <div className="wp-dialog__body">
        <p>You write it on GitHub, in your PC's browser. The form opens empty.</p>
        <p>To have wayPoint fill in its details, open Settings, About in wayPoint on the PC.</p>
        <p>You need a GitHub account. Issues are public: anyone can read them.</p>
      </div>
      <div className="wp-dialog__actions">
        <button type="button" className="wp-button" onClick={onClose}>Close</button>
        <PcLink page={[`report-${kind}`]} className="wp-button wp-button--primary">Open on GitHub</PcLink>
      </div>
    </Over>
  );
}

/** What App draws over the page in the tablet's version. */
export function OnThePc({ reporting, onClose }: { reporting: ReportKind | null; onClose: () => void }) {
  return (
    <>
      {reporting && <Report kind={reporting} onClose={onClose} />}
      <Question />
    </>
  );
}
