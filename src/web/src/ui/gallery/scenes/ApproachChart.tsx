import { ApproachChart } from '../../data/ApproachChart.tsx';
import type { FlownApproach } from '../../lib/approach.ts';
import { APPROACH_TABLE, APPROACH_WORDS, approach, noApproach, poorApproach } from '../recorded.ts';
import { apart } from '../apart.ts';
import { State } from '../State.tsx';

const VIEWS: Record<string, [string, FlownApproach]> = {
  whole: ['the four lanes and the two gates', approach], gaps: ['a gap, no speed, no flaps and no glide path', poorApproach], none: ['no approach was recorded', noApproach],
};
export const views = Object.keys(VIEWS), stillAlike = true;
export const kept: [number, number][] = [[1392, 814], [390, 844]];

export default function Scene({ view = 'whole' }: { view?: string }) {
  const [name, one] = VIEWS[view];
  return <div style={{ maxWidth: 1160, padding: 24 }}><State name={name}><div style={{ width: '100%' }}><ApproachChart approach={one} words={APPROACH_WORDS} {...APPROACH_TABLE} /></div></State></div>;
}

/** No word stands outside of the chart or on another one, and each reason is told once, in the chart or under it. */
export function check(view = 'whole'): string[] {
  const wrong = apart();
  const reasons = [...document.querySelectorAll('svg.wl-chart text, .wl-approach-chart__notes li')].filter((e) => /Not drawn|not judged/.test(e.textContent!)).length, wanted = { whole: 0, gaps: 3, none: 4 }[view];
  if (reasons !== wanted) wrong.push(`${reasons} reasons are told, not ${wanted}`);
  const fills = new Set([...document.querySelectorAll('svg.wl-chart .wl-approach-chart__note')].map((n) => `${n.hasAttribute('data-quiet')} ${getComputedStyle(n).fill}`));
  if (view === 'gaps' && innerWidth > 700 && fills.size !== 2) wrong.push('what can not be told looks as what was measured');
  return wrong;
}
