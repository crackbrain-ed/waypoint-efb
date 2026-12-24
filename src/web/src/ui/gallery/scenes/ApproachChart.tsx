import { ApproachChart } from '../../data/ApproachChart.tsx';
import type { FlownApproach } from '../../lib/approach.ts';
import { APPROACH_TABLE, APPROACH_WORDS, approach, noApproach, poorApproach } from '../recorded.ts';
import { State } from '../State.tsx';

const VIEWS: Record<string, [string, FlownApproach]> = {
  whole: ['the four lanes and the two gates', approach], gaps: ['a gap, no speed, no flaps and no glide path', poorApproach], none: ['no approach was recorded', noApproach],
};
export const views = Object.keys(VIEWS);

export default function Scene({ view = 'whole' }: { view?: string }) {
  const [name, one] = VIEWS[view];
  return <div style={{ maxWidth: 1160, padding: 24 }}><State name={name}><div style={{ width: '100%' }}><ApproachChart approach={one} words={APPROACH_WORDS} {...APPROACH_TABLE} /></div></State></div>;
}

/** No word stands outside of the chart or on another one, and each reason is told once, in the chart or under it. */
export function check(view = 'whole'): string[] {
  const wrong: string[] = [], chart = document.querySelector('.wl-approach-chart__lanes')!, room = chart.getBoundingClientRect();
  const words = [...chart.querySelectorAll('text')].map((t) => ({ text: t.textContent, at: t.getBoundingClientRect() }));
  for (const [i, a] of words.entries()) {
    if (a.at.left < room.left - 1 || a.at.right > room.right + 1 || a.at.top < room.top - 6 || a.at.bottom > room.bottom + 6) wrong.push(`"${a.text}" stands outside of the chart`);
    for (const b of words.slice(i + 1)) if (Math.min(a.at.right, b.at.right) - Math.max(a.at.left, b.at.left) > 1 && Math.min(a.at.bottom, b.at.bottom) - Math.max(a.at.top, b.at.top) > 4) wrong.push(`"${a.text}" and "${b.text}" cover each other`);
  }
  const reasons = [...document.querySelectorAll('.wl-approach-chart__lanes text, .wl-approach-chart__notes li')].filter((e) => /Not drawn|not judged/.test(e.textContent!)).length, wanted = { whole: 0, gaps: 3, none: 4 }[view];
  if (reasons !== wanted) wrong.push(`${reasons} reasons are told, not ${wanted}`);
  const fills = new Set([...document.querySelectorAll('.wl-approach-chart__lanes .wl-approach-chart__note')].map((n) => `${n.hasAttribute('data-quiet')} ${getComputedStyle(n).fill}`));
  if (view === 'gaps' && innerWidth > 700 && fills.size !== 2) wrong.push('what can not be told looks as what was measured');
  return wrong;
}
