import { TypeStrips, type StripType } from '../../data/TypeStrips.tsx';
import { apart } from '../apart.ts';
import { STRIPS, types } from '../recorded.ts';
import { State } from '../State.tsx';

const VIEWS: Record<string, [name: string, shown: StripType[]][]> = {
  three: [['three types', types]],
  long: [['long names, some without a figure, one with a higher limit', [{ ...types[0], name: 'Example Twinjet Long Range with the large doors', note: '3 without G' }, { ...types[1], name: 'Example Propeller', landings: [], median: null, note: 'no landing with G' }, { ...types[2], limit: { at: 2.6, text: 'hard 2.6', short: '2.6' } }]]],
  few: [['one landing on one type', [{ ...types[1], landings: types[1].landings.slice(0, 1), median: null }]], ['a type without a figure beside another', [{ ...types[0], note: '3 without G' }, { ...types[1], landings: [], median: null, note: 'none with G' }]], ['none', []]],
};
export const views = Object.keys(VIEWS), stillAlike = true;
const both: [number, number][] = [[1392, 814], [390, 844]];
export const kept = { three: both, long: both.slice(1), few: [] };

export default function Scene({ view = 'three' }: { view?: string }) {
  return (
    <div style={{ display: 'grid', gap: 20, maxWidth: 740, padding: '16px 24px' }}>
      {VIEWS[view].map(([name, shown]) => <State name={name} key={name}><div style={{ width: '100%' }}><TypeStrips {...STRIPS} types={shown} /></div></State>)}
    </div>
  );
}

export function check(view = 'three'): string[] {
  const wrong = apart(), points = document.querySelectorAll('svg.wl-chart .wl-chart__dot').length, wanted = VIEWS[view].flatMap(([, all]) => all).reduce((n, t) => n + t.landings.length, 0);
  if (points !== wanted) wrong.push(`${points} landings, not ${wanted}`);
  for (const chart of document.querySelectorAll('svg.wl-chart')) { const room = chart.getBoundingClientRect(); if ([...chart.querySelectorAll('circle')].some((c) => c.getBoundingClientRect().left < room.left || c.getBoundingClientRect().right > room.right)) wrong.push('a landing stands outside of the chart'); }
  return wrong;
}
