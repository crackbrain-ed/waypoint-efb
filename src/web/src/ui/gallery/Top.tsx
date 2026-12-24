import type { ReactNode } from 'react';

/** The place at the top of a stage, as wide as on the page: the values and the sentence, and the press beside or below them. */
export function Top({ children, side }: { children: ReactNode; side?: ReactNode }) {
  return (
    <div className="wl-app-shell">
      <div className="wl-app-shell__nav" />
      <div className="wl-app-shell__main">
        <div />
        <div className="wl-app-shell__stage">
          <div className="wl-app-shell__top">
            <div className="wl-app-shell__now">{children}</div>
            {side && <div className="wl-app-shell__side">{side}</div>}
          </div>
        </div>
      </div>
    </div>
  );
}
