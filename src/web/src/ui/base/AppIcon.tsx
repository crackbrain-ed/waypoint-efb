import { Drawing } from './Icon.tsx';

/** The sign of an app or a service, before its name. `state` never stands alone: a failed app is said in words too. */
export function AppIcon({ id, state, label }: { id: string; state?: 'dim' | 'lit' | 'failed'; label?: string }) {
  return (
    <svg className="wl-app-icon" data-state={state} viewBox="0 0 24 24" role={label ? 'img' : undefined} aria-label={label} aria-hidden={label ? undefined : true}>
      <Drawing prefix="wl-app-" name={id} known={window.wlAppIcons} />
    </svg>
  );
}
