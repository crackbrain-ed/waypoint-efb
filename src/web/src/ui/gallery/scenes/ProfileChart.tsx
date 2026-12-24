import { useState } from 'react';
import { ProfileChart, type ProfileChartProps } from '../../data/ProfileChart.tsx';
import { distance, flight, read, underWay } from '../recorded.ts';
import { State } from '../State.tsx';

const VIEWS: Record<string, [string, ProfileChartProps][]> = {
  flight: [['flown over the plan, with a gap', flight]],
  reading: [['the reading under the finger', flight]],
  focus: [['the reading by the arrow keys', flight]],
  ahead: [['under way: what is ahead has its estimate as a small dot', underWay]],
  real: [['over the distance, with the real flight', distance]],
  parts: [['only the plan', { ...flight, flown: [], gaps: [], lineWords: 'the plan', marks: flight.marks.map(({ flown: _, height: __, ...m }) => m) }], ['only flown', { ...flight, plan: [], marks: [], lineWords: 'flown' }]],
  empty: [['nothing was recorded', { ...flight, flown: [], plan: [], gaps: [], marks: [], stages: [], levels: [], ticks: [], label: 'No track was recorded', lineWords: '' }]],
};
export const views = Object.keys(VIEWS);
export const keys = { focus: ['Tab'] };

export default function Scene({ view = 'flight' }: { view?: string }) {
  const [at, setAt] = useState<number | null>(view === 'reading' ? 64 : view === 'focus' ? 71 : null);
  return (
    <div style={{ display: 'grid', gap: 24, maxWidth: 1160, padding: 24 }}>
      {VIEWS[view].map(([name, props]) => <State name={name} key={name}><div style={{ width: '100%' }}><ProfileChart {...props} reading={{ value: read(at), onRead: setAt, step: 5, none: 'No time chosen', press: 'example' }} /></div></State>)}
    </div>
  );
}

/** No word stands outside of the chart or on another one, and a line that was flown is told from a planned one by more than its colour. */
export function check(view = 'flight'): string[] {
  const wrong: string[] = [];
  for (const chart of document.querySelectorAll('svg.wl-chart')) {
    const room = chart.getBoundingClientRect(), words = [...chart.querySelectorAll('text')].map((t) => ({ text: t.textContent, at: t.getBoundingClientRect() }));
    for (const [i, a] of words.entries()) {
      if (a.at.left < room.left - 1 || a.at.right > room.right + 1 || a.at.top < room.top - 6 || a.at.bottom > room.bottom + 1) wrong.push(`"${a.text}" stands outside of the chart`);
      for (const b of words.slice(i + 1)) if (Math.min(a.at.right, b.at.right) - Math.max(a.at.left, b.at.left) > 1 && Math.min(a.at.bottom, b.at.bottom) - Math.max(a.at.top, b.at.top) > 4) wrong.push(`"${a.text}" and "${b.text}" cover each other`);
    }
  }
  for (const sign of document.querySelectorAll('.wl-profile-chart__sign')) if (Math.abs(sign.getBoundingClientRect().width - 18) > 6) wrong.push(`a sign is ${sign.getBoundingClientRect().width} px wide`);
  const gaps = VIEWS[view].flatMap(([, p]) => p.gaps ?? []).length, told = [...document.querySelectorAll('.wl-profile-chart__notes li')].filter((l) => /^Not recorded/.test(l.textContent!)).length;
  if (told !== gaps) wrong.push(`${told} of ${gaps} gaps are told to the eye`);
  const dash = (kind: string) => { const line = document.querySelector(`.wl-profile-chart__${kind}`); return line && getComputedStyle(line).strokeDasharray; }, looks = ['flown', 'plan', 'real'].map(dash).filter(Boolean);
  if (new Set(looks).size !== looks.length) wrong.push('two lines have the same look');
  if (view === 'focus' && !document.activeElement?.matches('.wl-profile-chart')) wrong.push('the keys do not reach the chart');
  return wrong;
}
