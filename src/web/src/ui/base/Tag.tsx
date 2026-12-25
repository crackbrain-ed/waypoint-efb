import type { ReactNode } from 'react';

/** A short word that changes how the text beside it is read: "Your turn", "plan", "likely". `muted`: it says that something is not read. */
export function Tag({ tone = 'plain', children }: { tone?: 'turn' | 'plain' | 'caution' | 'muted'; children: ReactNode }) {
  return <span className="wl-tag" data-tone={tone}>{children}</span>;
}
