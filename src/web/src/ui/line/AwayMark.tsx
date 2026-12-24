import type { Words } from './geometry.ts';

/** The place on the line where the pilot has to be back. `soon`: under three minutes. */
export function AwayMark({ x, top, bottom, words, soon = false }: { x: number; top: number; bottom: number; words: Words; soon?: boolean }) {
  return (
    <g className="wl-away-mark" data-soon={soon}>
      <line className="wl-away-mark__line" x1={x} x2={x} y1={top} y2={bottom} />
      <text className="wl-away-mark__word" x={words.x} y={words.y}>{words.text}</text>
    </g>
  );
}
