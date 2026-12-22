import { Fragment, useContext, useEffect, useRef, useState } from 'react';
import type { AppChoice } from '../answer.ts';
import type { AppsView } from '../state.ts';
import { appStates, ForgetApp, SimListNote } from './AppControls.tsx';
import { LockContext } from './LockButton.tsx';
import { Dialog } from './Modal.tsx';
import { Reading } from './Reading.tsx';
import { Failed } from './RecoveryDialog.tsx';
import { ToolTile } from './ToolTile.tsx';

export interface AppCalls {
  appChoices: (from: 'installed' | 'running') => Promise<{ apps: AppChoice[] }>;
  browseApp: () => Promise<{ app: AppChoice | null }>;
}

/** What Flows knows of the apps on this PC. `readApps` reads it again and changes nothing. */
export interface FoundApps { apps?: AppsView; looking: boolean; problem: string | null; scan: () => void; readApps: () => Promise<void>;
  /** Forgets an app the pilot added before; a refusal is told here, not on the page behind. */
  forget: (id: string, refused: (words: string) => void) => void; busy: boolean }

type From = 'found' | 'installed' | 'running' | 'browse';
const ways: [From, string][] = [['installed', 'Installed'], ['running', 'Running now'], ['browse', 'Browse']];

/** "Add an app" on Flows, with what was `found` on this PC and is not on yet; without it the first run's "Add your own".
    An entry is picked by the id the core gave it: the page never names a file. */
export function AddApp({ appChoices, browseApp, found, onPick, onClose }: AppCalls & { found?: FoundApps; onPick: (app: AppChoice) => void; onClose: () => void }) {
  const { here } = useContext(LockContext);
  const [from, setFrom] = useState<From>(found ? 'found' : 'installed');
  const [list, setList] = useState<AppChoice[] | null>(null);
  const [problem, setProblem] = useState<string | null>(null);
  const [browsing, setBrowsing] = useState(false);
  // "Scan again" was pressed here: what it was refused with is said here too.
  const [scanned, setScanned] = useState(false);
  const away = found?.apps?.canChange === false;
  // An answer for a tab left, or for a closed dialog, is dropped.
  const look = useRef(0);
  useEffect(() => () => { look.current += 1; }, []);
  useEffect(() => {
    const mine = ++look.current;
    setList(null);
    setProblem(null);
    if (from === 'browse' || away) return;
    if (from === 'found') {
      // The first look at this PC: reading the installed list makes the core look, and nothing is posted for it.
      if (!found?.apps || found.apps.scanned) return;
      appChoices('installed').then(() => found.readApps()).catch((e: Error) => { if (mine === look.current) setProblem(e.message); });
      return;
    }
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
  if (away) {
    return (
      <Dialog title="Add an app">
        <div className="wp-dialog__body"><p>Changes are made on the PC.</p></div>
        <div className="wp-dialog__actions"><button type="button" className="wp-button" onClick={onClose}>Close</button></div>
      </Dialog>
    );
  }
  const off = found?.apps?.groups.flatMap((g) => g.apps.filter((a) => !a.tool && !a.on).map((a) => ({ ...a, group: g.id }))) ?? [];
  // Set aside while a new look is under way.
  const wrong = problem ?? (scanned && !found?.looking ? found?.problem ?? null : null);
  const looking = !!found && (found.looking || (found.apps?.scanned === false && !wrong));
  return (
    <Dialog title={found ? 'Add an app' : 'Add your own'}>
      <div className="wp-dialog__body">
        <div className="wp-tabs" role="tablist" aria-label="Where to look">
          {(found ? [['found', 'Found'] as [From, string], ...ways] : ways).map(([id, words]) => (
            <button type="button" className="wp-tab" role="tab" aria-selected={from === id} key={id} onClick={() => setFrom(id)}>{words}</button>
          ))}
        </div>
        {from === 'found' ? (
          <>
            {looking && <Reading id="apps" />}
            {found?.apps?.simListReadable === false && <SimListNote />}
            {off.length > 0 ? (
              <div>
                {off.map((app) => (
                  <Fragment key={app.id}>
                    <button type="button" className="wp-list-row wp-list-row--interactive" onClick={() => onPick({ id: app.id, name: app.name })}>
                      <span className="wp-list-row__lead"><ToolTile id={app.id} group={app.group} tint="slate" size="sm" /></span>
                      <span className="wp-list-row__main">
                        <span className="wp-list-row__title">{app.name}</span>
                        <span className="wp-list-row__meta">{appStates[app.state]}</span>
                      </span>
                    </button>
                    {/* Added before and taken off every flow: what wayPoint keeps of it is seen nowhere else. */}
                    {app.group === 'own' && <ForgetApp app={app} busy={found!.busy} post={() => { setProblem(null); found!.forget(app.id, setProblem); }} />}
                  </Fragment>
                ))}
              </div>
            ) : !looking && !wrong && <p>No other app was found. Look under Installed, Running now or Browse.</p>}
          </>
        ) : from === 'browse' ? (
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
        <Failed error={wrong} />
      </div>
      <div className="wp-dialog__actions">
        {found && from === 'found' && (
          <button type="button" className="wp-button wp-button--ghost" disabled={looking} onClick={() => { setProblem(null); setScanned(true); found.scan(); }}>Scan again</button>
        )}
        <button type="button" className="wp-button" onClick={onClose}>Cancel</button>
      </div>
    </Dialog>
  );
}
