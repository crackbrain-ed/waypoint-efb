import { RunwayView, type RunwayLanding } from '../../data/RunwayView.tsx';
import { apart } from '../apart.ts';
import { inWind, landing, LANDINGS, RUNWAY } from '../measures.ts';
import { State } from '../State.tsx';

const VIEWS: Record<string, [name: string, landings: readonly RunwayLanding[]][]> = {
  twenty: [['the last landings', LANDINGS]],
  one: [['one landing', LANDINGS.slice(-1)], ['one firm landing', [landing(0, 1700, -20, 1.72)]]],
  far: [['far before the threshold, far along and far off, one without its touchdown', [landing(0, -1200, 10, 1.3), landing(1, 9400, -10, 1.6), landing(2, 1500, 150, 1.2), landing(3, 1400, 0, null), landing(4, 1600, -10, 1.7)]]],
  wind: [['from ahead and from the right', [inWind(landing(0, 2100, 10, 1.24), -8, -9)]], ['40 kt from the left', [inWind(landing(0, 1700, -20, 1.72), 0, 40)]], ['4 kt from behind', [inWind(landing(0, 1500, 0, 1.2), 4, 0)]], ['too little to blow, and not known', [inWind(landing(0, 1400, 0, 1.2), -1, 0)]]],
  alike: [['all on one place, the newest without one', [...[0, 1, 2, 3].map((i) => landing(i, 1500, 0, 1.2)), landing(4, null, null, 1.3)]], ['the centreline of three not known', [landing(0, 1200, null, 1.3), landing(1, 2100, 10, 1.6), landing(2, 1700, null, 1.6), landing(3, 1500, null, 1.2)]], ['none', []]],
};
export const views = Object.keys(VIEWS), stillAlike = true;
const BOTH: [number, number][] = [[1280, 800], [390, 844]];
export const kept = { twenty: BOTH, one: BOTH, far: BOTH, wind: BOTH, alike: BOTH.slice(0, 1) };

export default function Scene({ view = 'twenty' }: { view?: string }) {
  return <div style={{ maxWidth: 1160, padding: '8px 18px' }}>{VIEWS[view].map(([name, landings]) => <State name={name} key={name}><div style={{ width: '100%' }}><RunwayView {...RUNWAY} landings={landings} /></div></State>)}</div>;
}

/** Every touchdown lies whole on the runway that is drawn, and each drawing says how much larger sideways is. */
export function check(view = 'twenty'): string[] {
  const wrong = apart(), points = document.querySelectorAll('svg.wl-chart .wl-chart__dot, svg.wl-chart .wl-runway-view__across'), wanted = VIEWS[view].flatMap(([, all]) => all).filter((l) => l.past !== null).length;
  if (points.length !== wanted) wrong.push(`${points.length} touchdowns, not ${wanted}`);
  for (const p of points) if (!p.closest('[data-beyond]')) { const at = p.getBoundingClientRect(), room = p.closest('svg')!.querySelector('rect.wl-runway-view__ground')!.getBoundingClientRect(); if (at.left < room.left || at.right > room.right + 1 || at.top < room.top || at.bottom > room.bottom) wrong.push('a touchdown stands beside the runway'); }
  if (view === 'far' && (document.querySelectorAll('[data-beyond] path').length !== 4 || document.querySelectorAll('div[data-beyond]').length !== 1)) wrong.push('a landing beyond the drawing has no sign or no words');
  const said = [...document.querySelectorAll('.wl-runway-view__larger')];
  if (said.length !== document.querySelectorAll('svg.wl-chart').length || !said.every((s) => /drawn \d+ times larger/.test(s.textContent!))) wrong.push('a drawing does not say how much larger sideways is');
  return wrong;
}
