import type { ReactNode } from 'react';

/** A short word that changes how the text beside it is read: "Your turn", "plan", "likely". */
export function Tag({ tone = 'plain', children }: { tone?: 'turn' | 'plain' | 'caution'; children: ReactNode }) {
  return <span className="wl-tag" data-tone={tone}>{children}</span>;
}
