import { useEffect, useRef, useState } from 'react';
import type { SetupPost } from '../answer.ts';
import type { AppMoment, AppRow, SetupView } from '../state.ts';
import { Icon } from './Icon.tsx';
import { Select } from './Select.tsx';
import { ToolTile } from './ToolTile.tsx';

const states: Record<AppRow['state'], string> = {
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

/** The words an added program gets after its name: kept on Enter and on leaving the field. */
function StartOptions({ app, busy, post }: { app: AppRow; busy: boolean; post: (...sent: SetupPost) => void }) {
  const [typed, setTyped] = useState<string | null>(null);
  // What the core kept is shown; what it refused stays to be corrected.
  useEffect(() => setTyped(null), [app.options]);
  const save = () => {
    if (busy || typed === null) return;
    if (typed.trim() === app.options) setTyped(null);
    else post('apps/app', { id: app.id, options: typed });
  };
  const id = `options-${app.id}`;
  return (
    <div className="wp-field">
      <label className="wp-field__label" htmlFor={id}>Start options (optional)</label>
      <input className="wp-input" id={id} type="text" value={typed ?? app.options} autoComplete="off" autoCapitalize="off" spellCheck={false}
        aria-describedby={`${id}-help`} onChange={(e) => setTyped(e.target.value)} onBlur={save}
        onKeyDown={(e) => { if (e.key === 'Enter') save(); }} />
      <p className="wp-field__help" id={`${id}-help`}>
        Words this program needs after its name. Most apps need none. Example: ReShade's inject64.exe needs FlightSimulator2024.exe here, and starts Before MSFS.
      </p>
    </div>
  );
}

/** SimAppPro and SimAppPro2, both switched on. */
const bothWinctrl = (apps: AppRow[]) => ['simapppro', 'simapppro2'].every((id) => apps.some((a) => a.id === id && a.on));

function Row({ app, group, view, busy, post }: { app: AppRow; group: string; view: SetupView; busy: boolean; post: (...sent: SetupPost) => void }) {
  const change = view.apps!.canChange;
  const starts = app.tool && view.starting.on ? view.starting.tools.find((t) => t.id === app.id) : undefined;
  const closes = app.tool && view.closing.on ? view.closing.tools.find((t) => t.id === app.id) : undefined;
  const controls = change && (app.tool ? !!(starts || closes) : app.on);
  return (
    <div className="wp-list-row">
      <span className="wp-list-row__lead">
        {app.tool ? <ToolTile id={app.id} size="sm" /> : <ToolTile id={app.id} group={group} tint="slate" size="sm" />}
      </span>
      <span className="wp-list-row__main">
        <span className="wp-list-row__title">{app.name}</span>
        <span className="wp-list-row__meta">{!change && !app.tool && `${app.on ? 'On' : 'Off'} · `}{states[app.state]}</span>
      </span>
      <span />
      <span className="wp-list-row__trail">
        {change && !app.tool && (
          <button type="button" className="wp-switch" role="switch" aria-checked={app.on} aria-label={app.name} disabled={busy}
            onClick={() => post('apps/app', { id: app.id, on: !app.on })}><span className="wp-switch__thumb" /></button>
        )}
      </span>
      {controls && (
        <div className="wp-conn__edit">
          <div className="wp-conn__edit-row">
            {app.tool ? (
              <>
                {starts && <Tick label={`Start ${app.name}`} words="Start" checked={starts.start} busy={busy}
                  tick={(start) => post('starting/tool', { id: app.id, start })} />}
                {closes && <Tick label={`Close ${app.name}`} words="Close after the flight" checked={closes.close} busy={busy}
                  tick={(close) => post('closing/tool', { id: app.id, close })} />}
              </>
            ) : (
              <>
                <span className="wp-conn__edit-label" id={`moment-l-${app.id}`}>Starts</span>
                <Select id={`moment-${app.id}`} labelId={`moment-l-${app.id}`} choices={moments} value={app.moment} placeholder="Choose"
                  onPick={(moment) => { if (!busy) post('apps/app', { id: app.id, moment: moment as AppMoment }); }} />
                <Tick label={`Close ${app.name} after the flight`} words="Close after the flight" checked={app.close} busy={busy}
                  tick={(close) => post('apps/app', { id: app.id, close })} />
              </>
            )}
          </div>
          {app.options !== undefined && <StartOptions app={app} busy={busy} post={post} />}
        </div>
      )}
    </div>
  );
}

/** "Your apps": what was found on the PC and what the pilot added, each with what wayPoint does with it. */
export function YourApps({ view, busy, looking, post, scan, onAdd }: {
  view: SetupView; busy: boolean; looking: boolean; post: (...sent: SetupPost) => void; scan: () => void; onAdd: () => void;
}) {
  const apps = view.apps;
  // The first look is asked for once, by the first page that shows the card.
  const asked = useRef(false);
  useEffect(() => {
    if (asked.current || !apps || apps.scanned || !apps.canChange) return;
    asked.current = true;
    scan();
  }, [apps]);
  if (!apps) return null;
  return (
    <section className="wp-card wp-card--compact" aria-label="Your apps">
      <div className="wp-card__header">
        <h2 className="wp-card__title">Your apps</h2>
        {apps.canChange && (
          <span>
            <button type="button" className="wp-button wp-button--ghost wp-button--sm" disabled={looking} onClick={scan}>Scan again</button>
            <button type="button" className="wp-button wp-button--sm" onClick={onAdd}>Add your own</button>
          </span>
        )}
      </div>
      {!apps.canChange && <p className="wp-inline-note"><Icon name="info" />Changes are made on the PC.</p>}
      {looking && <p className="wp-inline-note" role="status"><Icon name="search" />Looking for your apps...</p>}
      {!apps.simListReadable && <p className="wp-inline-note"><Icon name="info" />wayPoint can't tell which apps the sim starts itself.</p>}
      {apps.groups.map((group) => (
        <div role="group" aria-labelledby={`apps-${group.id}`} key={group.id}>
          <h3 className="wp-card__meta" id={`apps-${group.id}`}>{group.title}</h3>
          {group.apps.map((app) => <Row key={app.id} app={app} group={group.id} view={view} busy={busy} post={post} />)}
          {bothWinctrl(group.apps) && (
            <p className="wp-inline-note"><Icon name="info" />SimAppPro and SimAppPro2 are both on. They drive the same WINCTRL hardware, so one is usually enough.</p>
          )}
        </div>
      ))}
    </section>
  );
}
