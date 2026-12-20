import { useContext, useEffect, useRef, useState } from 'react';
import type { AppChoice } from '../answer.ts';
import { LockContext } from './LockButton.tsx';
import { Dialog } from './Modal.tsx';
import { Reading } from './Reading.tsx';
import { Failed } from './RecoveryDialog.tsx';
import { ToolTile } from './ToolTile.tsx';

export interface AppCalls {
  appChoices: (from: 'installed' | 'running') => Promise<{ apps: AppChoice[] }>;
  browseApp: () => Promise<{ app: AppChoice | null }>;
}

type From = 'installed' | 'running' | 'browse';
const ways: [From, string][] = [['installed', 'Installed'], ['running', 'Running now'], ['browse', 'Browse']];

/** "Add your own". An entry is picked by the id the core gave it: the page never names a file. */
export function AddApp({ appChoices, browseApp, onPick, onClose }: AppCalls & { onPick: (app: AppChoice) => void; onClose: () => void }) {
  const { here } = useContext(LockContext);
  const [from, setFrom] = useState<From>('installed');
  const [list, setList] = useState<AppChoice[] | null>(null);
  const [problem, setProblem] = useState<string | null>(null);
  const [browsing, setBrowsing] = useState(false);
  // An answer for a tab left, or for a closed dialog, is dropped.
  const look = useRef(0);
  useEffect(() => () => { look.current += 1; }, []);
  useEffect(() => {
    const mine = ++look.current;
    setList(null);
    setProblem(null);
    if (from === 'browse') return;
    appChoices(from).then((answer) => { if (mine === look.current) setList(answer.apps); },
      (e: Error) => { if (mine === look.current) setProblem(e.message); });
  }, [from]);
  const browse = async () => {
    const mine = ++look.current;
    setBrowsing(true);
    setProblem(null);
    try {
      const { app } = await browseApp();
      if (mine === look.current && app) onPick(app);
    } catch (e) {
      if (mine === look.current) setProblem((e as Error).message);
    }
    setBrowsing(false);
  };
  return (
    <Dialog title="Add your own">
      <div className="wp-dialog__body">
        <div className="wp-tabs" role="tablist" aria-label="Where to look">
          {ways.map(([id, words]) => (
            <button type="button" className="wp-tab" role="tab" aria-selected={from === id} key={id} onClick={() => setFrom(id)}>{words}</button>
          ))}
        </div>
        {from === 'browse' ? (
          <>
            {here === 'device' ? <p>Choose program files on the PC.</p> : (
              <>
                <p>Windows' file window opens on the PC. Pick the program's .exe file.</p>
                <button type="button" className="wp-button" disabled={browsing} onClick={() => void browse()}>Open the file window</button>
              </>
            )}
          </>
        ) : list === null ? (!problem && <Reading id="programs" />)
          : list.length === 0 ? <p>Nothing found here.</p>
            : list.map((app) => (
              <button type="button" className="wp-list-row wp-list-row--interactive" key={app.id} onClick={() => onPick(app)}>
                <span className="wp-list-row__lead"><ToolTile id={app.id} tint="slate" size="sm" /></span>
                <span className="wp-list-row__main"><span className="wp-list-row__title">{app.name}</span></span>
              </button>
            ))}
        <Failed error={problem} />
      </div>
      <div className="wp-dialog__actions">
        <button type="button" className="wp-button" onClick={onClose}>Cancel</button>
      </div>
    </Dialog>
  );
}
