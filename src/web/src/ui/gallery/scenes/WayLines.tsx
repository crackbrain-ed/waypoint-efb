import { WayLines, type WayPoint } from '../../data/WayLines.tsx';
import { apart } from '../apart.ts';
import { WAY, way } from '../measures.ts';
import { State } from '../State.tsx';

const TOLD = [-4, -12, -22, -25, -24, -21, -20, -9, -3], MET = [-2, -6, -13, -16, -19, -14, -12, -7, 2];
const VIEWS: Record<string, [name: string, points: WayPoint[]][]> = {
  told: [['told and met', way(TOLD, MET)]],
  gaps: [['points that were not passed, and one alone', way(TOLD, [-2, -6, null, -16, null, null, -12, -7, 2])], ['a wind of more than 30 kt', way([10, 30, 60, 84, 80, 71, 55, 20, 4], [8, 35, 72, 97, 91, 66, 50, 25, 9])]],
  one: [['nothing told', way(TOLD.map(() => null), MET)], ['nothing at all', []]],
};
export const views = Object.keys(VIEWS);
/** Met draws itself, and the chart keeps its still picture itself. */
export const stillElsewhere = true;
const BOTH: [number, number][] = [[1280, 800], [390, 844]];
export const kept = { told: BOTH, gaps: BOTH, one: BOTH.slice(0, 1) };

export default function Scene({ view = 'told' }: { view?: string }) {
  return <div style={{ maxWidth: 1160, padding: '8px 18px' }}>{VIEWS[view].map(([name, points]) => <State name={name} key={name}><div style={{ width: '100%' }}><WayLines {...WAY} points={points} /></div></State>)}</div>;
}

/** Both lines stay inside of the drawing. */
export function check(): string[] {
  const wrong = apart();
  for (const line of document.querySelectorAll('svg.wl-chart [data-way] path')) { const at = line.getBoundingClientRect(), room = line.closest('svg')!.getBoundingClientRect(); if (at.left < room.left - 1 || at.right > room.right + 1 || at.top < room.top - 1 || at.bottom > room.bottom + 1) wrong.push('a line leaves the chart'); }
  return wrong;
}
