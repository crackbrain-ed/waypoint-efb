import { Drawing } from '../base/Icon.tsx';

export type StripState = 'notRunning' | 'running' | 'failed';
export interface StripApp { id: string; name: string; icon?: string; state: StripState }
export interface AppStripProps {
  apps: readonly StripApp[];
  /** What is said of an app behind its name. */
  states: Record<StripState, string>;
  /** How many signs at most; what is left over is a figure. */
  max?: number;
  /** The apps are being started: the small steps stand there instead, never both. */
  starting?: boolean;
}

const LOOKS = { notRunning: 'dim', running: 'lit', failed: 'failed' } as const;

/** Those that are shown, in their own order. A failed one is always among them, before any other. */
export function shownApps(apps: readonly StripApp[], max: number): StripApp[] {
  const failed = apps.filter((a) => a.state === 'failed').slice(0, max), rest = apps.filter((a) => a.state !== 'failed').slice(0, max - failed.length);
  return apps.filter((a) => failed.includes(a) || rest.includes(a));
}

/** The signs of the apps wayPoint starts, under their stop. On a phone it is there only when one has failed. */
export function AppStrip({ apps, states, max = 6, starting = false }: AppStripProps) {
  if (starting || apps.length === 0) return null;
  const shown = shownApps(apps, max), left = apps.filter((a) => !shown.includes(a)), failed = (all: readonly StripApp[]) => all.some((a) => a.state === 'failed');
  const said = (a: StripApp) => `${a.name}, ${states[a.state]}`;
  return (
    <ul className="wl-app-strip" data-failed={failed(apps)}>
      {shown.map((a) => (
        <li className="wl-app-strip__app" data-state={a.state} key={a.id}>
          <svg className="wl-app-icon wl-app-strip__sign" data-state={LOOKS[a.state]} viewBox="0 0 24 24" aria-hidden="true"><Drawing prefix="wl-app-" name={a.icon ?? ''} known={window.wlAppIcons} /></svg>
          <span className="wl-said">{said(a)}</span>
        </li>
      ))}
      {left.length > 0 && (
        <li className="wl-app-strip__app wl-app-strip__more" data-state={failed(left) ? 'failed' : undefined}>
          <span aria-hidden="true">+{left.length}</span>
          <span className="wl-said">{left.map(said).join('; ')}</span>
        </li>
      )}
    </ul>
  );
}
