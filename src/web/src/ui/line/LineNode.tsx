import type { PlacedStop, Words } from './geometry.ts';
import { signAt } from './sign.ts';

/** A stop or a gate, drawn into the line: its mark with the sign, its name and its last line. A point where its words have no room. */
export function LineNode({ stop, last, x, y, look, wordsX, wordY, timeY, signX, align, words, share, said }: PlacedStop & { /** How much of its words is there. */ said?: number; /** How much of it is there, 0 to 1, while another look takes its place. */ share?: number; /** The end of the line it stands at. */ align?: 'left' | 'right'; /** Its words begin or end at `wordsX`, for a stop on an edge. In the middle there without it. */ words?: Words['anchor'] }) {
  if (look === 'dot') return <circle className="wl-line__start" data-done={stop.state === 'done'} cx={x} cy={y} r="5" data-align={align} opacity={share} />;
  const style = words && { textAnchor: words };
  return (
    <g className="wl-line-node" data-align={align} data-state={stop.state} data-yours={stop.yours || undefined} opacity={share}>
      {look === 'full' && stop.state === 'working' && [19, 24].map((r) => <circle key={r} className="wl-line-node__ring" cx={x} cy={y} r={r} />)}
      {look === 'full' && <circle className="wl-line-node__mark" cx={x} cy={y} r="15" />}
      {look === 'full' && <g className="wl-line-node__sign">{signAt(stop.icon, x - 9, y - 9)}</g>}
      {signX !== undefined && <g className="wl-line-node__beside" opacity={said}>{signAt(stop.icon, signX, wordY - 14)}</g>}
      {look === 'full' && stop.state === 'skipped' && <line className="wl-line-node__strike" x1={x - 14} y1={y + 14} x2={x + 14} y2={y - 14} />}
      {stop.label && <text className="wl-line-node__word" x={wordsX} y={wordY} style={style} opacity={said}>{stop.label}</text>}
      {last && <text className="wl-line-node__time" x={wordsX} y={timeY} style={style} opacity={said}>{last}</text>}
    </g>
  );
}
