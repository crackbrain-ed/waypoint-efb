// The approaches of the scene "insights-approach", the newest first. Its data file has only the words: the points are these.
import type { LaneApproach } from '../data/ApproachLanes.tsx';
import type { ApproachPoint } from '../lib/approach.ts';
import { approachAt } from './recorded.ts';

const [last, ...before] = Array.from({ length: 50 }, (_, n) => approachAt(n));
const changed = (a: LaneApproach, change: (p: ApproachPoint) => Partial<ApproachPoint>): LaneApproach => ({ ...a, points: a.points.map((p) => ({ ...p, ...change(p) })) });
/** Not every flight has its gear and flaps down at the same place. */
const some = before.map((a, n) => changed(a, (p) => ({ gearDown: p.distanceNm < 6.5 + (n % 4) / 4, flaps: p.distanceNm > 8.6 ? 1 : p.distanceNm > 5.1 ? 2 : p.distanceNm > 4.2 + (n % 3) / 4 ? 3 : 4 })));
const drawn: Record<string, LaneApproach[]> = {
  usual: [last, ...some.slice(0, 20)],
  /** Of a book of 179 the newest 50. */
  all: [last, ...some],
  ten: [last, ...some.slice(0, 9)],
  'less recorded': [{ ...changed(last, (p) => ({ flaps: null, ...(p.distanceNm > 6 && p.distanceNm < 7.5 && { heightFt: null, speedKt: null, gearDown: null }) })), touchdownSpeedKt: null }, ...some.slice(0, 3)],
  one: [last],
  nothing: [{ ...changed(last, () => ({ heightFt: null, speedKt: null, flaps: null, gearDown: null })), touchdownSpeedKt: null }],
  none: [],
};
/** Without an answer the same approaches are drawn. */
export const flown: Record<string, LaneApproach[]> = { ...drawn, waits: drawn.ten, "can't tell": drawn['less recorded'] };
