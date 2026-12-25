import { AppIcon } from './AppIcon.tsx';
import { Icon } from './Icon.tsx';

/**
 * A ring around a sign while wayPoint works. With a `share` from 0 to 1 it fills to it and does not turn; without one it
 * turns only while `work` is on, and where it can't turn it is a plain, muted ring. The sentence beside it says what is going on and for how long, so the ring says nothing.
 */
export function WorkingRing({ icon, app, work, share }: { icon: string; /** The sign of the app it is about, in place of `icon`. */ app?: string; work: boolean; share?: number }) {
  // Round ends would draw a dot where nothing is done yet.
  const filled = share === undefined ? undefined : Math.min(1, Math.max(0, share || 0)) * 100;
  return (
    <span className="wl-working-ring" data-work={work && filled === undefined ? 'on' : 'off'} aria-hidden="true">
      <svg className="wl-working-ring__ring" viewBox="0 0 36 36">
        <circle className="wl-working-ring__track" cx="18" cy="18" r="16" />
        {(work || filled !== undefined) && <circle className="wl-working-ring__fill" cx="18" cy="18" r="16" pathLength="100" style={filled === undefined ? undefined : { strokeDasharray: `${filled} 100`, strokeLinecap: filled ? undefined : 'butt' }} />}
      </svg>
      {app ? <AppIcon id={app} /> : <Icon name={icon} size={18} />}
    </span>
  );
}
