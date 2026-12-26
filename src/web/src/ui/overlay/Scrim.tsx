import type { Ref } from 'react';

export interface ScrimProps {
  /** A press beside what is open. Where it was goes along: a clear one may hand it on. */
  onPress?: (x: number, y: number) => void;
  /** Dims the page; without it the ground is clear and only takes the press. */
  dim?: boolean;
  ref?: Ref<HTMLDivElement>;
}

/** The ground between the page and what lies over it. It takes every press beside that, so none reaches the page by mistake. */
export function Scrim({ onPress, dim = false, ref }: ScrimProps) {
  return <div className="wl-scrim" ref={ref} data-dim={dim || undefined} aria-hidden="true" onClick={(e) => onPress?.(e.clientX, e.clientY)} />;
}
