import { useEffect, useRef } from 'react';
import { WorkingRing } from '../base/WorkingRing.tsx';
import { useName } from './rowName.ts';

export interface SliderProps {
  /** Not needed in a Row: the slider has the row's. */
  label?: string;
  /** What it stands at. The page keeps it, also while it moves. */
  value: number;
  min: number;
  max: number;
  step?: number;
  /** Behind the number: "%". */
  unit?: string;
  press: string;
  /** Every value on the way. The page gives it back as `value`. */
  onMove: (value: number) => void;
  /** The value it was let go at: with the finger, the mouse, the key, or by leaving it. */
  onSet: (value: number) => void;
  /** An earlier value is being saved. It can go on moving. */
  busy?: boolean;
  disabled?: boolean;
}

/** A number in a range, with the number beside it. */
export function Slider({ label, value, min, max, step = 1, unit, press, onMove, onSet, busy = false, disabled = false }: SliderProps) {
  const range = useRef<HTMLInputElement>(null), moved = useRef<number | null>(null), key = useRef(false), set = useRef(onSet);
  useEffect(() => { set.current = onSet; });
  const letGo = () => {
    if (moved.current === null) return;
    const at = moved.current;
    moved.current = null;
    set.current(at);
  };
  // The browser's own "change" is the end of a drag; React's onChange is each step. A key that is held gives one with each step.
  useEffect(() => {
    const one = range.current!, end = () => { if (!key.current) letGo(); };
    one.addEventListener('change', end);
    return () => one.removeEventListener('change', end);
  }, []);
  const says = unit ? `${value} ${unit}` : `${value}`;
  return (
    <span className="wl-slider">
      {busy && <WorkingRing icon="hourglass" work />}
      <input type="range" className="wl-slider__range" ref={range} min={min} max={max} step={step} value={value} {...useName(label)} aria-valuetext={says} aria-busy={busy || undefined}
        data-press={press} disabled={disabled}
        onChange={(e) => { moved.current = Number(e.target.value); onMove(moved.current); }}
        // A touch the browser takes over ends without a "change".
        onPointerUp={letGo} onPointerCancel={letGo}
        onKeyDown={() => { key.current = true; }} onKeyUp={() => { key.current = false; letGo(); }} onBlur={() => { key.current = false; letGo(); }} />
      <b className="wl-slider__value">{says}</b>
    </span>
  );
}
