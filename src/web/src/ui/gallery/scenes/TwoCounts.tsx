import { TwoCounts, type Count } from '../../data/TwoCounts.tsx';
import { COUNTS } from '../measures.ts';
import { State } from '../State.tsx';

const [late, rest] = COUNTS.groups;
const VIEWS: Record<string, [name: string, groups: readonly Count[]]> = {
  two: ['two groups', COUNTS.groups],
  ends: ['none and all of them, a long name, and a group of none', [{ ...late, count: 0, of: 8 }, { ...rest, name: 'All others, with a name that needs more than the one line it has on a phone', count: 116 }, { id: 'none', name: 'At night', count: 0, of: 0 }]],
};
export const views = Object.keys(VIEWS), stillAlike = true;
const BOTH: [number, number][] = [[1280, 800], [390, 844]];
export const kept = { two: BOTH, ends: BOTH.slice(1) };

export default function Scene({ view = 'two' }: { view?: string }) {
  const [name, groups] = VIEWS[view];
  return <div style={{ maxWidth: 760, padding: '8px 18px' }}><State name={name}><div style={{ width: '100%' }}><TwoCounts {...COUNTS} groups={groups} /></div></State></div>;
}

/** Every bar is as long as its count says. */
export function check(view = 'two'): string[] {
  return [...document.querySelectorAll('.wl-two-counts')].flatMap((row, i) => {
    const { count, of } = VIEWS[view][1][i], [all, part] = [...row.querySelectorAll('rect')].map((r) => r.getBoundingClientRect().width), wanted = of ? count / of : 0;
    return [...(Math.abs(part / all - wanted) > 0.01 ? [`the bar of ${count} of ${of} is wrong`] : []), ...(row.querySelector('b')!.textContent === `${count} of ${of}` ? [] : ['a bar has no count'])];
  });
}
