import { meet, type Box } from '../line/geometry.ts';
import { signAt } from '../line/sign.ts';

export interface SunMarkProps {
  /** Its room: the line's own. */
  width: number;
  height: number;
  /** Where the sun rises or sets, on the line. None: no mark. */
  at?: { x: number; y: number } | null;
  kind?: 'sunset' | 'sunrise';
  /** "Sunset 10:21Z". It is also what a screen reader hears. */
  time?: string | null;
  /** Nothing of the mark stands lower than this: the small steps begin there. Where they begin too near to the line there is no mark. */
  floor?: number;
  /** What stands there already. Where its words would cover others it stands over the line, and where there is no room either there is no mark. */
  taken?: readonly Box[];
  /** How far it is night, 0 to 1. */
  stars?: number;
}

const STARS = 46;
/** The mark hangs so far under the line, clear of the names of the stops above it. */
const UNDER = 108;
/** Nearer than this its sign would touch the line or the aircraft. */
const NEAR = 44;
/** Half of the mark's words. They stand clear of the ends of the line, where it fades: 64 px, on a phone 32. */
const HALF = 46, SMALL = 600;
/** So far over the line its words end at least, and so far up it may stand. */
const CLEAR = 30, HIGH = 160;
const box = (x: number, y: number): Box => ({ left: x - HALF, right: x + HALF, top: y - 28, bottom: y + 23 });
/** Where the mark stands: under the line, or over it where words are under it. Null: there is no room, and its time is only in the lists of the weather. */
export function sunPlace({ width, height, at, floor, taken = [] }: Pick<SunMarkProps, 'width' | 'height' | 'at' | 'floor' | 'taken'>): { y: number; box: Box } | null {
  const edge = (width < SMALL ? 32 : 64) + HALF;
  if (!at || at.x <= edge || at.x >= width - edge) return null;
  const under = Math.min(at.y + UNDER, height - 26, (floor ?? height) - 26);
  if ((floor === undefined || floor - 26 >= at.y + NEAR) && !taken.some((t) => meet(t, { ...box(at.x, under), top: under + 8 }))) return { y: under, box: box(at.x, under) };
  for (let y = at.y - CLEAR - 23; y >= Math.max(30, at.y - HIGH); y -= 8) if (!taken.some((t) => meet(t, box(at.x, y)))) return { y, box: box(at.x, y) };
  return null;
}
/** The same stars each time, over the upper half of the room, never in rows: the two steps have nothing to do with each other (0.618 with 0.377 drew lines). */
const sky = Array.from({ length: STARS }, (_, i) => ({ x: (i * 0.7549) % 1, y: 0.03 + 0.5 * ((i * 0.5698) % 1), r: 0.7 + ((i * 7) % 8) / 10 }));

/** Sunset or sunrise by the line, and the stars of the night. Drawn inside the line's picture, under everything on it. */
export function SunMark({ width, height, at, kind, time, floor, taken, stars = 0 }: SunMarkProps) {
  const night = Number.isFinite(stars) ? Math.min(1, Math.max(0, stars)) : 0;
  const place = at && kind && time ? sunPlace({ width, height, at, floor, taken }) : null, y = place?.y ?? 0;
  return (
    <>
      {night > 0 && <g className="wl-sun-mark__stars" style={{ opacity: night }} aria-hidden="true">{sky.map((s, i) => <circle key={i} className="wl-sun-mark__star" cx={Math.round(s.x * width)} cy={Math.round(s.y * height)} r={s.r} />)}</g>}
      {place && at && (
        <g className="wl-sun-mark" data-kind={kind}>
          <g className="wl-sun-mark__sign">{signAt(kind === 'sunset' ? 'moon' : 'sun', at.x - 9, y - 26)}</g>
          <line className="wl-sun-mark__line" x1={at.x - 16} x2={at.x + 16} y1={y} y2={y} />
          <text className="wl-sun-mark__time" x={at.x} y={y + 19}>{time}</text>
        </g>
      )}
    </>
  );
}
