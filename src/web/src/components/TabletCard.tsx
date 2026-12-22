import { createContext, useCallback, useContext, useEffect, useRef, useState } from 'react';
import { tabletCalls, type TabletCalls, type TabletView } from '../answer.ts';
import { Icon } from './Icon.tsx';
import { LockContext } from './LockButton.tsx';
import { codeOf, wordsOf } from './PinFields.tsx';

/** A test gives its own. */
export const TabletContext = createContext<TabletCalls>(tabletCalls);

/** MSFS runs, or nothing says whether it does: then wayPoint doesn't say that it does. */
const waits = (view: TabletView, does: string) => (view.unsure
  ? `wayPoint can't tell whether MSFS is running. It ${does} the app when MSFS is closed.`
  : `MSFS is running. wayPoint ${does} the app when MSFS is closed.`);

function words(view: TabletView): string {
  switch (view.state) {
    case 'off': return 'Show wayPoint in the tablet inside MSFS 2024. wayPoint adds one small app to your Community folder. An icon in the sim\'s toolbar comes with it.';
    case 'adds': case 'updates': case 'removes': return waits(view, view.state);
    case 'added': return 'Added. MSFS shows it after its next start.';
    case 'notFound': return `wayPoint can't find your Community folder.${view.removing ? ' It removes the app once the folder is there.' : ''}`;
    case 'foreign': return `A folder named ${view.folder} is there and is not wayPoint's. wayPoint leaves it alone.`;
    case 'failed': return `Windows did not let wayPoint write there: ${(view.reason ?? '').replace(/\.$/, '')}.`;
    case 'someLeft': return "Removed. Some files in that folder are not wayPoint's. They were left.";
    case 'leftOut': return "This copy of wayPoint doesn't hold the app for the tablet.";
  }
}

/** Settings › Phone and tablet, on the PC only: puts wayPoint into the tablet inside MSFS, and takes it out. */
export function TabletCard() {
  const calls = useContext(TabletContext);
  const onDevice = useContext(LockContext).here === 'device';
  const [view, setView] = useState<TabletView | null>(null);
  const [problem, setProblem] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  // Only the newest answer is shown: a look that lands after a press must not undo it.
  const newest = useRef(0);
  const pressing = useRef(false);
  const read = useCallback(() => {
    if (pressing.current) return;
    const mine = ++newest.current;
    calls.get().then((v) => { if (newest.current === mine) setView(v); }, () => {});
  }, [calls]);
  // It changes by itself, when MSFS is closed.
  useEffect(() => {
    if (onDevice) return;
    read();
    const id = window.setInterval(read, 3000);
    return () => window.clearInterval(id);
  }, [read, onDevice]);

  if (onDevice || !view) return null;
  const press = (call: () => Promise<TabletView>) => () => {
    if (pressing.current) return;
    pressing.current = true;
    newest.current++;
    setBusy(true);
    setProblem(null);
    call().then(setView, (e) => { if (codeOf(e) !== 'locked') setProblem(wordsOf(e)); })
      .finally(() => { pressing.current = false; setBusy(false); });
  };
  const button = (label: string, call: () => Promise<TabletView>, quiet = false) => (
    <button type="button" className={quiet ? 'wp-button wp-button--ghost wp-button--sm' : 'wp-button wp-button--sm'} disabled={busy} onClick={press(call)}>{label}</button>
  );
  const { state, wanted } = view;
  const remove = state === 'added' || state === 'updates' || (wanted && ['foreign', 'failed', 'leftOut'].includes(state));
  return (
    <section className="wp-card wp-card--compact" aria-label="In the sim's tablet">
      <div className="wp-list-row">
        <span className="wp-list-row__lead"><span className="wp-icon-tile wp-icon-tile--sm" data-tint="slate"><Icon name="tablet" /></span></span>
        <span className="wp-list-row__main">
          <span className="wp-list-row__title">In the sim's tablet</span>
          <span className="wp-list-row__meta" role="status">{words(view)}</span>
        </span>
        <span />
        <span className="wp-list-row__trail">
          {(state === 'off' || state === 'someLeft') && button('Add to the tablet', calls.add)}
          {state === 'adds' && button('Cancel', calls.remove, true)}
          {state === 'notFound' && button('Choose the folder', calls.folder)}
          {remove && state !== 'failed' && button('Remove', calls.remove, true)}
        </span>
        {state === 'failed' && (
          <div className="wp-conn__edit">
            <div className="wp-conn__edit-row">
              {button('Try again', wanted ? calls.add : calls.remove)}
              {remove && button('Remove', calls.remove, true)}
            </div>
          </div>
        )}
      </div>
      {remove && <p className="wp-inline-note"><Icon name="info" />Remove it here before you uninstall wayPoint.</p>}
      {problem && <p className="wp-field__error" role="alert">{problem}</p>}
    </section>
  );
}
