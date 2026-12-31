import type { PlacedSector, StationKind } from './geometry.ts';
import { signAt } from './sign.ts';

const SIGNS: Record<StationKind, string> = { delivery: 'clipboard', ground: 'stage-taxi-out', tower: 'tower', approach: 'atc-approach', control: 'atc-control' };

/** Where the next sector begins: a tick across the line, with the station and its frequency beside it. */
export function SectorMark({ mark, x, y, words, sign, frequency, likely, two, said }: PlacedSector & { said?: number }) {
  return (
    <g className="wl-sector-mark" opacity={said}>
      <line className="wl-sector-mark__tick" x1={x} x2={x} y1={y - 9} y2={y + 9} />
      {sign && mark.station && <g className="wl-sector-mark__sign">{signAt(SIGNS[mark.station], sign.x, sign.y)}</g>}
      <text className="wl-sector-mark__name" x={words.x} y={words.y}>
        {mark.label}{frequency && (two ? <tspan x={words.x} dy="17">{frequency}</tspan> : `, ${frequency}`)}{likely && <tspan className="wl-sector-mark__likely">, {likely}</tspan>}
      </text>
    </g>
  );
}
