import { DayGrid } from '../../data/DayGrid.tsx';
import { apart } from '../apart.ts';
import { year } from '../recorded.ts';
import { State } from '../State.tsx';

export const stillAlike = true;
export const kept: [number, number][] = [[1392, 814], [390, 844]];
const label = (days: number) => `${days} days with a flight or an imported session`;
const short = { ...year, from: '2025-12-10', days: year.days.filter((d) => d.date >= '2025-12-10') };

export default function Scene() {
  return (
    <div style={{ display: 'grid', gap: 20, maxWidth: 740, padding: '16px 24px' }}>
      <State name="a year, half of it on a phone"><div style={{ width: '100%' }}><DayGrid {...year} label={label} press="you.day" /></div></State>
      <State name="five weeks"><div style={{ width: '100%' }}><DayGrid {...short} label={label} press="you.day" /></div></State>
      <State name="no flight yet"><div style={{ width: '100%' }}><DayGrid {...year} days={[]} label={label} press="you.day" /></div></State>
    </div>
  );
}

export function check(): string[] {
  const wrong = apart(), [grid] = document.querySelectorAll('svg.wl-chart'), room = grid.getBoundingClientRect(), days = [...grid.querySelectorAll('.wl-day-grid__day')];
  if (days.length !== (innerWidth <= 560 ? 181 : 365)) wrong.push(`${days.length} days`);
  if (days.some((d) => { const at = d.getBoundingClientRect(); return at.right > room.right + 1 || at.width < 7; })) wrong.push('a day is outside of the grid or too small to see');
  return wrong;
}
