import { PlanSpread, type SpreadRow } from '../../data/PlanSpread.tsx';
import { apart } from '../apart.ts';
import { PLAN, spread, spreads } from '../measures.ts';
import { State } from '../State.tsx';

const VIEWS: Record<string, [name: string, rows: SpreadRow[]][]> = {
  twenty: [['the last 20 flights', spreads(20)]],
  many: [['179 flights', spreads(179)]],
  few: [['four flights: no middle yet', spreads(4)], ['the last flight can\'t be told, nor can a whole measure', [spread('Air time', [3, -2, 4, 1, 0, null]), spread('Taxi out', [null, null, null, null, null, null])]]],
  alike: [['one flight', spreads(1)], ['every flight as planned', [spread('Air time', [0, 0, 0, 0, 0, 0])]], ['none', []]],
};
export const views = Object.keys(VIEWS), stillAlike = true;
const BOTH: [number, number][] = [[1280, 800], [390, 844]];
export const kept = { twenty: BOTH, many: BOTH.slice(0, 1), few: BOTH, alike: BOTH.slice(0, 1) };

export default function Scene({ view = 'twenty' }: { view?: string }) {
  return <div style={{ maxWidth: 1160, padding: '8px 18px' }}>{VIEWS[view].map(([name, rows]) => <State name={name} key={name}><div style={{ width: '100%' }}><PlanSpread {...PLAN} rows={rows} /></div></State>)}</div>;
}

/** Every flight that can be told has its point inside of the drawing. */
export function check(view = 'twenty'): string[] {
  const wrong = apart(), points = document.querySelectorAll('svg.wl-chart .wl-chart__dot'), wanted = VIEWS[view].flatMap(([, rows]) => rows).reduce((n, r) => n + r.flights.filter(Boolean).length, 0);
  if (points.length !== wanted) wrong.push(`${points.length} points, not ${wanted}`);
  for (const p of points) { const at = p.getBoundingClientRect(), room = p.closest('svg')!.getBoundingClientRect(); if (at.left < room.left || at.right > room.right) wrong.push('a point stands outside of the chart'); }
  return wrong;
}
