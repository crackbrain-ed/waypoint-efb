import type { ReactNode } from 'react';
import { Icon } from './Icon.tsx';

/** A short word that changes how the text beside it is read: "Your turn", "plan", "likely". `muted`: it says that something is not read. `icon`: the sign of a caution. */
export function Tag({ tone = 'plain', icon, children }: { tone?: 'turn' | 'plain' | 'caution' | 'muted'; icon?: string; children: ReactNode }) {
  return <span className="wl-tag" data-tone={tone}>{icon && <Icon name={icon} size={18} />}{children}</span>;
}
