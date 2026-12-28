import { GroupRows, type GroupRow } from '../../data/GroupRows.tsx';
import { GROUPS } from '../measures.ts';
import { State } from '../State.tsx';

const VIEWS: Record<string, [name: string, rows: readonly GroupRow[], signs?: { each: string; middle: string | null }]> = {
  ticks: ['each flight and the middle, too few, not worked out yet, no flight', GROUPS.ticks, { each: 'a flight', middle: 'the middle, from 8 flights on' }],
  shares: ['a part of all, a long name, too few', GROUPS.shares],
};
export const views = Object.keys(VIEWS), stillAlike = true;
const BOTH: [number, number][] = [[1280, 800], [390, 844]];
export const kept = { ticks: BOTH, shares: BOTH };

export default function Scene({ view = 'ticks' }: { view?: string }) {
  const [name, rows, signs] = VIEWS[view];
  return <div style={{ maxWidth: 1112, padding: '8px 18px' }}><State name={name}><div style={{ width: '100%' }}><GroupRows rows={rows} signs={signs} /></div></State></div>;
}

/** Every bar is as long as its count says, and every tick stands at its value on the one scale of all rows. */
export function check(view = 'ticks'): string[] {
  const rows = VIEWS[view][1], each = rows.flatMap((r) => r.values?.each ?? []), low = Math.min(...each), high = Math.max(...each);
  // The scale is one for all rows only where every drawing begins and ends at the same place.
  const ends = new Set([...document.querySelectorAll('.wl-group-rows__drawing')].map((d) => { const { left, right } = d.getBoundingClientRect(); return `${Math.round(left)} ${Math.round(right)}`; }));
  return [...(ends.size > 1 ? [`the drawings stand at ${[...ends].join(', ')}`] : []), ...[...document.querySelectorAll('.wl-group-rows')].flatMap((row, i) => {
    const { share, values, figure } = rows[i], box = row.querySelector('svg')?.getBoundingClientRect(), told = row.querySelector('.wl-group-rows__figure')!.textContent === figure ? [] : ['a row has another figure'];
    const at = (e: Element) => { const { left, width } = e.getBoundingClientRect(); return (left + width / 2 - box!.left) / box!.width; };
    if (share) { const part = row.querySelector('.wl-group-rows__part')!.getBoundingClientRect().width / box!.width; if (Math.abs(part - share.count / share.of) > 0.01) told.push(`the bar of ${figure} is wrong`); }
    if (values) { const ticks = [...row.querySelectorAll('.wl-group-rows__each')].map(at), wanted = [...new Set(values.each)].map((v) => 0.01 + ((v - low) / (high - low)) * 0.98); if (ticks.length !== wanted.length || ticks.some((x, n) => Math.abs(x - wanted[n]) > 0.01)) told.push(`a tick of ${row.textContent} is not at its value`); }
    return told;
  })];
}
