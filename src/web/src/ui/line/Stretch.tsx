import type { Words } from './geometry.ts';

/** A marked part of the line with its word: a warning as a wave, over everything else of the line, or time offline. */
export function Stretch({ kind, path, words }: { kind: 'turbulence' | 'storms' | 'offline'; path?: string; words?: Words }) {
  return (
    <g className="wl-stretch" data-kind={kind}>
      {path && <path className="wl-stretch__path" d={path} />}
      {words && <text className="wl-stretch__word" x={words.x} y={words.y}>{words.text}</text>}
    </g>
  );
}
