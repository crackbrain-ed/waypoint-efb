import { useEffect, useRef } from 'react';
import type { SetupPost } from '../answer.ts';
import type { AppRow, SetupView } from '../state.ts';
import { AppControls, appStates, SimListNote, ticksOf, ToolControls, WinctrlNote } from './AppControls.tsx';
import { Icon } from './Icon.tsx';
import { Reading } from './Reading.tsx';
import { ToolTile } from './ToolTile.tsx';

function Row({ app, group, view, busy, post }: { app: AppRow; group: string; view: SetupView; busy: boolean; post: (...sent: SetupPost) => void }) {
  const change = view.apps!.canChange;
  const { starts, closes } = ticksOf(view, app.id);
  const controls = change && (app.tool ? !!(starts || closes) : app.on);
  return (
    <div className="wp-list-row">
      <span className="wp-list-row__lead">
        {app.tool ? <ToolTile id={app.id} size="sm" /> : <ToolTile id={app.id} group={group} tint="slate" size="sm" />}
      </span>
      <span className="wp-list-row__main">
        <span className="wp-list-row__title">{app.name}</span>
        <span className="wp-list-row__meta">{!change && !app.tool && `${app.on ? 'On' : 'Off'} · `}{appStates[app.state]}</span>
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
          {app.tool ? <ToolControls id={app.id} name={app.name} view={view} busy={busy} post={post} /> : <AppControls app={app} busy={busy} post={post} />}
        </div>
      )}
    </div>
  );
}

/** "Your apps", on the first run's last step: what was found on the PC and what the pilot added, each with what wayPoint does
    with it. On Flows each app has the same controls on its own line. */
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
      {looking && <Reading id="apps" />}
      {!apps.simListReadable && <SimListNote />}
      {apps.groups.map((group) => (
        <div role="group" aria-labelledby={`apps-${group.id}`} key={group.id}>
          <h3 className="wp-card__meta" id={`apps-${group.id}`}>{group.title}</h3>
          {group.apps.map((app) => <Row key={app.id} app={app} group={group.id} view={view} busy={busy} post={post} />)}
          {group.id === 'controls' && <WinctrlNote view={view} />}
        </div>
      ))}
    </section>
  );
}
