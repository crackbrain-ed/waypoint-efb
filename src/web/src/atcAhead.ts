// The ATC rows at the top of the Ahead column: who is online here and next on the plan route, always only likely.
import type { AheadItem, Measure } from './flightScreen.ts';
import type { AtcRow, Snapshot } from './state.ts';
import { formatAge, formatNumber } from './viewModel.ts';

/** The releases the outlines inside wayPoint were built from; a test compares them with the file. */
export const OUTLINES = { vatspy: 'v2612.1', tracon: 'v1.2.16' };

const MOST = 3;
const icon = 'radio-tower';
const named = (row: AtcRow) => [row.callsign, row.name].filter(Boolean).join(' · ');

export function atcRows(s: Snapshot): AheadItem[] {
  const atc = s.flight?.atc;
  if (!atc) return [];
  const readAt = s.flight?.network?.readAt;
  // The arrival airport's stations are on its card and in the "Online at" row.
  const own = (rows: AtcRow[]) => rows.filter((row) => !row.atArrival);
  // Two sectors can share one outline: room is left for the next one.
  const here = own(atc.here).slice(0, 2).map((row): AheadItem => ({ icon, atc: true, name: named(row), note: `${row.frequency} · you are likely in it` }));
  const next = own(atc.next).slice(0, MOST - here.length).map((row): AheadItem => ({
    icon, atc: true, name: named(row), note: `${row.frequency} · likely`,
    when: row.distanceNm === null ? undefined : `${formatNumber(row.distanceNm)} nm`, min: row.minutes === null ? undefined : `${Math.round(row.minutes)} min`,
  }));
  const said: AheadItem[] = atc.state === 'cantTell' ? [{ icon, atc: true, name: 'Next ATC: not known', note: atc.why ?? '' }]
    : atc.state === 'none' ? [{ icon, atc: true, name: 'No ATC seen online ahead', note: `VATSIM's data${readAt ? `, read ${formatAge(readAt, s.now)}` : ''}` }]
      : [];
  return [...here, ...next, ...said, ...atc.nearUnplaced.map((callsign): AheadItem => ({
    icon, atc: true, name: '', note: `${callsign} is online near you; its area is not in wayPoint's sector data`,
  }))];
}

export const atcMeasure = (s: Snapshot): Measure => {
  const readAt = s.flight?.network?.readAt;
  return {
    source: 'VATSIM data', age: readAt ? formatAge(readAt, s.now) : undefined, stale: s.flight?.network?.state === 'unknown',
    method: `Outlines: VATSpy data ${OUTLINES.vatspy}, SimAware TRACON ${OUTLINES.tracon}. No heights: likely only.`,
  };
};
