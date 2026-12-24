import { useState } from 'react';
import { TrendLine } from '../../data/TrendLine.tsx';
import { LANDINGS, landings } from '../recorded.ts';
import { apart } from '../apart.ts';
import { State } from '../State.tsx';

const START: Record<string, string> = { newest: 'f19', firm: 'f14', gap: 'f11', focus: 'f16' };
export const views = ['newest', 'firm', 'gap', 'few', 'focus'];
export const keys = { focus: ['Tab'] };

export default function Scene({ view = 'newest' }: { view?: string }) {
  const few = view === 'few', [value, setValue] = useState(START[view] ?? 'f13');
  const two = landings.slice(12, 14), one = landings.slice(11, 13);
  return (
    <div style={{ display: 'grid', gap: 24, maxWidth: 1160, padding: 24 }}>
      <State name={few ? 'two landings' : view === 'gap' ? 'one that was not recorded is chosen: the line has a gap' : view === 'firm' ? 'a firm one is chosen: hollow, not red' : 'the last 20, ten on a phone'}>
        <div style={{ width: '100%' }}><TrendLine {...LANDINGS} points={few ? two : landings} value={value} onPick={setValue} onOpen={() => {}} /></div>
      </State>
      {few && <State name="one landing: no line"><TrendLine {...LANDINGS} points={one} value="f12" onPick={() => {}} /></State>}
    </div>
  );
}

export function check(view = 'newest'): string[] {
  const wrong = apart(), charts = document.querySelectorAll('svg.wl-chart'), few = view === 'few', phone = innerWidth <= 560;
  if (charts.length !== 1) wrong.push(`${charts.length} charts are drawn`);
  // Two runs beside the one gap. Of the last ten the first stands alone before it: a point without a line.
  if (document.querySelectorAll('.wl-chart__line').length !== (few || phone ? 1 : 2)) wrong.push('the line does not break where a landing was not recorded');
  const points = document.querySelectorAll('.wl-chart__dot:not([data-chosen])').length;
  if (points !== (few ? 2 : phone ? 9 : 19)) wrong.push(`${points} points`);
  if (view === 'focus' && !document.activeElement?.matches('.wl-chart__place')) wrong.push('the keys do not reach the line');
  return wrong;
}
