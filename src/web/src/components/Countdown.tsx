import { useState, type CSSProperties } from 'react';
import { ringStart } from '../countdown.ts';

/**
 * The progress ring (README round 15, Progress): it empties linearly with Stop beside it. Mounted once per countdown
 * round, so it never jumps back. With reduced motion the part left is a still arc.
 */
export function CountdownRing({ label, secondsLeft, children }: { label: string; secondsLeft: number; children?: React.ReactNode }) {
  const [start] = useState(() => ringStart(secondsLeft));
  const { remaining } = ringStart(secondsLeft, start.total);
  return (
    <div className="wp-countdown" data-state="running"
      style={{ '--countdown': `${start.total}s`, '--remaining': remaining } as CSSProperties}>
      <svg className="wp-countdown__ring" viewBox="0 0 64 64" aria-hidden="true">
        <circle className="wp-countdown__track" cx="32" cy="32" r="28" />
        <circle className="wp-countdown__fill" cx="32" cy="32" r="28" style={{ animationDelay: `${start.delay}s` }} />
        <path className="wp-countdown__tick" d="M21 33l7 7 15-16" />
      </svg>
      <div className="wp-countdown__text">
        <span className="wp-countdown__label">{label}</span>
        <span className="wp-countdown__value" role="timer">{Math.max(0, secondsLeft)}</span>
      </div>
      {children}
    </div>
  );
}
