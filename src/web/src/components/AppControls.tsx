// What wayPoint does with one app: started or not, when, closed after the flight, and the words an added one starts with.
// A line of Flows and a row of "Your apps" in the first run share it. Every press names the app by the id the core gave it.
import { useEffect, useRef, useState } from 'react';
import type { SetupPost } from '../answer.ts';
import type { AppMoment, AppRow, SetupView } from '../state.ts';
import { Icon } from './Icon.tsx';
import { FindHelp } from './FindHelp.tsx';
import { withRole } from '../tools.ts';
import { Select } from './Select.tsx';
import { OPTIONS_EXAMPLE, SAME_HARDWARE } from '../oldNames.ts';
import { BookForMe, SwitchRow } from './SwitchRow.tsx';

export const appStates: Record<AppRow['state'], string> = {
  running: 'Running', notRunning: 'Not running', cantTell: "Can't tell if it runs", startedBySim: 'Started by the sim',
  missing: "wayPoint can't find its file",
};

const moments: { value: AppMoment; label: string }[] = [
  { value: 'withWayPoint', label: 'With wayPoint' }, { value: 'beforeSim', label: 'Before MSFS' },
  { value: 'simRuns', label: 'After MSFS is ready' },
];

const Tick = ({ label, words, checked, busy, tick }: { label: string; words: string; checked: boolean; busy: boolean; tick: (on: boolean) => void }) => (
  <label className="wp-choice">
    <button type="button" className="wp-checkbox" role="checkbox" aria-checked={checked} aria-label={label} disabled={busy} onClick={() => tick(!checked)}>
      <Icon name="check" className="wp-checkbox__check" /><Icon name="minus" className="wp-checkbox__mixed" />
    </button>
    <span className="wp-choice__label">{words}</span>
  </label>
);

/** The words an added program gets after its name: kept on Enter and on leaving the field, dropped on Escape. */
function StartOptions({ app, busy, post }: { app: AppRow; busy: boolean; post: (...sent: SetupPost) => void }) {
  const [typed, setTyped] = useState<string | null>(null);
  // Beside the state: a save may run before the next drawing, or after the sheet is gone.
  const text = useRef<string | null>(null);
  const write = (next: string | null) => {
    text.current = next;
    setTyped(next);
  };
  // What was sent and is not answered yet.
  const sent = useRef<string | null>(null);
  useEffect(() => { if (!busy) sent.current = null; }, [busy]);
  // What the core kept is shown. What it refused, and what was typed since, stays.
  useEffect(() => { if (text.current?.trim() === app.options) write(null); }, [app.options]);
  const save = () => {
    const next = text.current;
    if (next === null || next.trim() === (sent.current ?? app.options)) return;
    sent.current = next.trim();
    post('apps/app', { id: app.id, options: next });
  };
  // A press on another control takes the focus first: its click is let through before the save, which would switch it off.
  const now = useRef(save);
  now.current = save;
  const pressed = useRef(false);
  const left = useRef(false);
  useEffect(() => {
    const down = () => { pressed.current = true; };
    const up = () => {
      pressed.current = false;
      if (!left.current) return;
      left.current = false;
      setTimeout(() => now.current());
    };
    document.addEventListener('mousedown', down, true);
    document.addEventListener('mouseup', up, true);
    return () => {
      document.removeEventListener('mousedown', down, true);
      document.removeEventListener('mouseup', up, true);
    };
  }, []);
  const id = `options-${app.id}`;
  return (
    <div className="wp-field">
      <label className="wp-field__label" htmlFor={id}>Start options (optional)</label>
      <input className="wp-input" id={id} type="text" value={typed ?? app.options} autoComplete="off" autoCapitalize="off" spellCheck={false}
        aria-describedby={`${id}-help`} onChange={(e) => write(e.target.value)}
        onBlur={() => { if (pressed.current) left.current = true; else save(); }}
        onKeyDown={(e) => { if (e.key === 'Enter') save(); else if (e.key === 'Escape') write(null); }} />
      <p className="wp-field__help" id={`${id}-help`}>
        Words this program needs after its name. Most apps need none. Example: {OPTIONS_EXAMPLE.app}'s {OPTIONS_EXAMPLE.file} needs {OPTIONS_EXAMPLE.needs} here, and starts Before MSFS.
      </p>
    </div>
  );
}

/** Forgetting an app the pilot added. It is asked once, in place, and only "Forget it" sends anything. A line of Flows and a row of "Add an app" share it. */
export function ForgetApp({ app, busy, post }: { app: AppRow; busy: boolean; post: (...sent: SetupPost) => void }) {
  // Null until the first press: the line opens with the focus where it was.
  const [asks, setAsks] = useState<boolean | null>(null);
  const press = useRef<HTMLButtonElement>(null);
  const keep = useRef<HTMLButtonElement>(null);
  // Beside the state: a second press can come before the next drawing.
  const sent = useRef(false);
  const forget = () => {
    if (sent.current) return;
    sent.current = true;
    setAsks(false);
    post('apps/app', { id: app.id, forget: true });
  };
  useEffect(() => { if (asks !== null) (asks ? keep : press).current?.focus(); }, [asks]);
  if (!asks) {
    return (
      <div className="wp-flow-step__about">
        <p id={`forgets-${app.id}`}>wayPoint forgets its options and the file you approved. It asks first.</p>
        <button type="button" ref={press} id={`forget-press-${app.id}`} className="wp-button wp-button--ghost wp-button--sm" aria-label={`Forget this app: ${app.name}`} aria-describedby={`forgets-${app.id}`}
          disabled={busy} onClick={() => { sent.current = false; setAsks(true); }}>Forget this app</button>
      </div>
    );
  }
  return (
    <div className="wp-flow-step__about" role="group" aria-labelledby={`forget-${app.id}`} onKeyDown={(e) => { if (e.key === 'Escape') setAsks(false); }}>
      <p id={`forget-${app.id}`}>
        Forget {app.name}? wayPoint forgets its start options, where its file is and the file you approved, on this PC. The app itself is not removed or closed. Flights you have flown keep its name, and a copy you saved earlier with Reset still holds its options.
      </p>
      <span>
        <button type="button" ref={keep} className="wp-button wp-button--ghost wp-button--sm" onClick={() => setAsks(false)}>Keep it</button>
        <button type="button" className="wp-button wp-button--sm" disabled={busy} onClick={forget}>Forget it</button>
      </span>
    </div>
  );
}

/** SimAppPro and SimAppPro2, both switched on; one added by hand before wayPoint knew it goes by its name. */
const bothWinctrl = (apps: AppRow[]) => SAME_HARDWARE
  .every(([id, name]) => apps.some((a) => a.on && (a.id === id || a.name === name)));

export const WinctrlNote = ({ view }: { view: SetupView }) => (bothWinctrl(view.apps?.groups.flatMap((g) => g.apps) ?? []) ? (
  <p className="wp-inline-note"><Icon name="info" />SimAppPro and SimAppPro2 are both on. They drive the same WINCTRL hardware, so one is usually enough.</p>
) : null);

export const SimListNote = () => (
  <p className="wp-inline-note"><Icon name="info" />wayPoint can't tell which apps the sim starts itself: the sim's start list could not be read.</p>
);

/** The ticks of a program wayPoint starts and closes by its own rules: each only while its main switch is on. */
export const ticksOf = (view: SetupView, id: string) => ({
  starts: view.starting.on ? view.starting.tools.find((t) => t.id === id) : undefined,
  closes: view.closing.on ? view.closing.tools.find((t) => t.id === id) : undefined,
});

/** The controls of a program wayPoint starts and closes by its own rules. */
export function ToolControls({ id, name, view, busy, post }: { id: string; name: string; view: SetupView; busy: boolean; post: (...sent: SetupPost) => void }) {
  const { starts, closes } = ticksOf(view, id);
  if (!starts && !closes) return null;
  return (
    <div className="wp-conn__edit-row">
      {starts && <Tick label={`Start ${name}`} words="Start it" checked={starts.start} busy={busy} tick={(start) => post('starting/tool', { id, start })} />}
      {closes && <Tick label={`Close ${name} after the flight`} words="Close after the flight" checked={closes.close} busy={busy} tick={(close) => post('closing/tool', { id, close })} />}
    </div>
  );
}

interface ForMe { view: SetupView; busy: boolean; post: (...sent: SetupPost) => void }

/** vAMSYS's opened line: booking, with what it means for the account beside the switch. */
export const BookingControls = ({ view, busy, post }: ForMe) => (
  <>
    <BookForMe on={view.bookForMe === true} busy={busy} set={(on) => post('airline/window', { on })} />
    <p className="wp-conn__quiet">Off, you pick the flight and book it yourself, in wayPoint's window.</p>
  </>
);

/** What wayPoint's plugin in vPilot's folder is up to, in one line. */
const pluginWords: Record<SetupView['vPilot']['state'], string> = {
  ready: "wayPoint's plugin is in vPilot.",
  nextStart: "It works from vPilot's next start.",
  waits: 'vPilot is running: wayPoint changes its plugin once vPilot has closed.',
  leftOut: 'This build of wayPoint holds no vPilot plugin.',
  notFound: "wayPoint can't find vPilot on this PC.",
  foreign: "Another file of that name is in vPilot's Plugins folder: wayPoint leaves it alone.",
  failed: "wayPoint couldn't change vPilot's Plugins folder.",
};

/** Connecting vPilot, in its opened line: the line's own switch starts it. */
export function ConnectControls({ view, busy, post }: ForMe) {
  const { on, state, older } = view.vPilot;
  return (
    <>
      <SwitchRow id="connect-for-me" label="Connect vPilot for me" on={on} busy={busy} set={(next) => post('vpilot/connect', { on: next })}
        help="wayPoint connects vPilot when your filing is on VATSIM and you are at the gate, and disconnects it once you are parked. Each after a countdown you can stop." />
      {(on || state !== 'ready') && <p className="wp-conn__quiet">{on && older
        ? "vPilot still runs wayPoint's older plugin. ATC messages start after vPilot's next start." : pluginWords[state]}</p>}
      <FindHelp id={withRole('client')} />
    </>
  );
}

/** The controls of one of the pilot's own apps, on the PC only. `start` adds the tick that switches it on or off, where no switch of its own says so. */
export function AppControls({ app, busy, post, start }: { app: AppRow; busy: boolean; post: (...sent: SetupPost) => void; start?: boolean }) {
  return (
    <>
      <div className="wp-conn__edit-row">
        {start && <Tick label={`Start ${app.name}`} words="Start it" checked={app.on} busy={busy} tick={(on) => post('apps/app', { id: app.id, on })} />}
        <span className="wp-conn__edit-label" id={`moment-l-${app.id}`}>When</span>
        <Select id={`moment-${app.id}`} labelId={`moment-l-${app.id}`} choices={moments} value={app.moment} placeholder="Choose"
          onPick={(moment) => post('apps/app', { id: app.id, moment: moment as AppMoment })} />
        <Tick label={`Close ${app.name} after the flight`} words="Close after the flight" checked={app.close} busy={busy}
          tick={(close) => post('apps/app', { id: app.id, close })} />
      </div>
      {app.options !== undefined && <StartOptions app={app} busy={busy} post={post} />}
    </>
  );
}
