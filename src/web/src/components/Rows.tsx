// The rows with a switch, used by the foot of Flows, the wallpaper card and Settings.
import type { ReactNode } from 'react';
import { Icon } from './Icon.tsx';
import { ToolTile } from './ToolTile.tsx';

/** A row with a switch: something wayPoint does on its own when it is on. */
export function SwitchRow({ tool, icon, title, on, note, busy, toggle, tip }: {
  /** Set where the row is about one program: its own picture stands on the tile. */
  tool?: string;
  icon: string; title: string; on: boolean; note?: string; busy: boolean; toggle: (on: boolean) => void;
  /** The faint "i" after the title, for a switch whose effect is not obvious. */
  tip?: ReactNode;
}) {
  return (
    <div className="wp-list-row">
      <span className="wp-list-row__lead">
        {tool ? <ToolTile id={tool} icon={icon} tint="slate" size="sm" /> : <span className="wp-icon-tile wp-icon-tile--sm" data-tint="slate"><Icon name={icon} /></span>}
      </span>
      <span className="wp-list-row__main">
        <span className="wp-list-row__title">{title}{tip}</span>
        <span className="wp-list-row__meta">{on ? 'On' : 'Off'}{note && ` · ${note}`}</span>
      </span>
      <span />
      <span className="wp-list-row__trail">
        <button type="button" className="wp-switch" role="switch" aria-checked={on} aria-label={title} disabled={busy}
          onClick={() => toggle(!on)}><span className="wp-switch__thumb" /></button>
      </span>
    </div>
  );
}

export const NoTools = () => <p className="wp-inline-note"><Icon name="info" />None of your apps was found and ticked at first run.</p>;
