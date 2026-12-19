import type { ReactNode } from 'react';
import { toolOf } from '../tools.ts';
import { AppIcon, hasDrawing } from './AppIcon.tsx';
import { Icon } from './Icon.tsx';

/** The tile of a tool, a service or an app. The icon says nothing of its own: the name always stands beside it. */
export function ToolTile({ id, group, icon, tint, size, className, starting, children }: {
  id: string; group?: string; icon?: string; tint?: string; size?: 'xs' | 'sm'; className?: string; children?: ReactNode;
  /** The tool is being started: the tile breathes and an arc runs round it. */
  starting?: boolean;
}) {
  return (
    <span className={['wp-icon-tile', size === 'xs' ? 'wp-icon-tile--xs' : size === 'sm' ? 'wp-icon-tile--sm' : null, starting ? 'wp-starting' : null, className].filter(Boolean).join(' ')}
      data-tint={tint ?? toolOf(id).tint}>
      {icon && !hasDrawing(id) ? <Icon name={icon} /> : <AppIcon id={id} group={group} />}
      {starting && <svg className="wp-arc" viewBox="0 0 40 40" aria-hidden="true"><circle cx="20" cy="20" r="18" pathLength="100" /></svg>}
      {children}
    </span>
  );
}
