// What the flight pages keep of today's in their lists and on the line: more warnings than the nearest, not all of them read.
import type { Snapshot } from '../state.ts';
import { load } from './snapshots.ts';

/** Two warnings ahead, more points than the list tells, and a warning service that did not send all. */
export function twoWarnings(s: Snapshot): Snapshot {
  const sector = s.flight!.sector!;
  sector.warnings.push({ kind: 'storms', near: 'XAAAD', aheadNm: 62, from: '2026-01-10T11:00:00+00:00', until: '2026-01-10T15:00:00+00:00', topFt: 35000, levelTold: true });
  Object.assign(sector, { read: 'part', more: 4 });
  return s;
}
/** Nothing was read, so nothing is known. */
export function noneRead(s: Snapshot): Snapshot {
  s.flight!.warning = null;
  Object.assign(s.flight!.sector!, { read: 'none', readAt: null, warnings: [] });
  return s;
}

/** The brief has more warnings on the route than its line names. */
export function longBrief(s: Snapshot): Snapshot {
  s.flight!.brief!.lines.find((l) => l.id === 'warnings')!.more = ['Thunderstorms near XAAAF, about 10:40Z, up to FL380.', 'Severe turbulence near XAAAG, about 10:42Z, level not told.'];
  return s;
}

export const carriedViews = (online: () => Snapshot) => ({
  stand: (): [Snapshot, boolean] => [longBrief(load('vatsim-ready')), false],
  warnings: (): [Snapshot, boolean] => [twoWarnings(online()), false], unread: (): [Snapshot, boolean] => [noneRead(online()), false],
});
