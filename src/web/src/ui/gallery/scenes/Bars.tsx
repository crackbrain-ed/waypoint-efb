import { Bars, type BarColumn, type BarsProps } from '../../data/Bars.tsx';
import { apart } from '../apart.ts';
import { State } from '../State.tsx';

const head = ['Aircraft', 'Hours'] as const;
const WEEKS = [1, 2, 2, 1, 3, 2, 0, 3, 1, 2], HOURS = [0, 0, 1, 1, 2, 3, 6, 9, 8, 4, 2];
const weeks: BarColumn[] = WEEKS.map((n, i) => ({ id: `w${i}`, name: i === 9 ? 'This week' : `${9 - i} weeks ago`, foot: i === 0 ? '9 weeks ago' : i === 9 ? 'this week' : undefined, over: n ? `${n}` : undefined, value: n, figure: `${n} flights` }));
const hours: BarColumn[] = HOURS.map((n, i) => ({ id: `h${i}`, name: `${12 + i}:00`, foot: `${12 + i}`, over: n ? `${n}` : undefined, value: n, figure: `${n} flights` }));
const EVENINGS = [38, 35, 41, 33, 36, 30, 34, 29, 31, 35, 28, 27, 30, 26, 28, 25, 24, 27, 23, 24];
const usual = (i: number) => [...EVENINGS.slice(Math.max(0, i - 4), i + 1)].sort((a, b) => a - b)[Math.floor(Math.min(4, i) / 2)];
const evenings: BarColumn[] = EVENINGS.map((min, i) => ({ id: `e${i}`, name: `Evening ${i + 1}`, foot: i === 0 ? '18 Oct' : i === 19 ? '10 Jan' : undefined, value: i === 7 ? null : min, figure: i === 7 ? 'Not recorded' : `${min} min`, line: { value: usual(i), figure: `${usual(i)} min` } }));
const MONTHS = [[4, 2], [6, 1], [5, 3], [7, 2], [4, 2], [6, 3], [8, 2], [7, 1], [9, 3], [6, 2], [4, 0]], NAMES = ['March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December', 'January'];
const months = (more: (i: number) => number[] = () => []): BarColumn[] => MONTHS.map((two, i) => {
  const all = [...two, ...more(i)], sum = all.reduce((a, b) => a + b, 0);
  return { id: NAMES[i], name: NAMES[i], foot: NAMES[i].slice(0, 3), value: sum, figure: `${sum} h`, parts: all.map((h) => ({ value: h, figure: `${h} h` })) };
});
const years: BarColumn[] = Array.from({ length: 24 }, (_, i) => { const n = 8 + ((i * 7) % 9), name = NAMES[i % 11]; return { id: `y${i}`, name: `${name}, ${i < 12 ? 'last' : 'this'} year`, foot: name.slice(0, 3), over: `${n}`, value: n, figure: `${n} flights` }; });
const ticks = (unit: string, ...all: number[]) => all.map((at) => ({ at, text: at ? `${at}${unit}` : '0' }));

const VIEWS: Record<string, [name: string, bars: BarsProps][]> = {
  rows: [
    ['hours by aircraft', { label: 'Hours by aircraft', head, rows: [{ id: 'a', label: 'Example Twinjet', figure: '61 h', share: 1 }, { id: 'b', label: 'Example Prop', figure: '22 h', share: 0.36 }, { id: 'c', label: 'Example Trijet', figure: '9 h', share: 0.15 }] }],
    ['none, and not recorded', { label: 'Taxi times', head: ['Airport', 'Minutes'], rows: [{ id: 'a', label: 'XEXA', figure: '12 min', share: 0.8 }, { id: 'b', label: 'XEXB', figure: '0 min', share: 0 }, { id: 'c', label: 'XEXC', figure: 'Not recorded', share: null }] }],
    ['long names', { label: 'Hours by aircraft', head, rows: [{ id: 'a', label: 'Example Twinjet with a name that goes on for a while', figure: '1,261 h 40 min', share: 1 }, { id: 'b', label: 'UnbrokenUnbrokenUnbroken', figure: '2 h', share: 0.02 }] }],
  ],
  columns: [
    ['flights a week, the newest marked', { label: 'Flights a week over the last 10 weeks', head: ['Week', 'Flights'], columns: weeks, marked: { id: 'w9', text: 'this week' }, bar: 'a week' }],
    ['by hour, the most marked', { label: 'Flights by local hour of the start', head: ['Hour', 'Flights'], columns: hours, marked: { id: 'h7', text: 'your usual hour' }, bar: 'an hour' }],
  ],
  evenings: [['with a line over them; one was not recorded', { label: 'Minutes from Dispatch to off blocks, last 20 evenings', head: ['Evening', 'Minutes'], columns: evenings, line: 'your usual, last 5', bar: 'an evening', marked: { id: 'e19', text: 'the last evening' }, ticks: ticks(' min', 0, 20, 40), none: 'not recorded' }], ['two years with their numbers: on a phone those that have room', { label: 'Flights a month', head: ['Month', 'Flights'], columns: years, marked: { id: 'y23', text: 'this month' }, bar: 'a month' }]],
  stacked: [
    ['hours by month, two types', { label: 'Block hours a month by aircraft', head: ['Month', 'Hours'], columns: months(), series: ['Example Twinjet', 'Example Prop'], ticks: ticks(' h', 0, 5, 10) }],
    ['four types', { label: 'Block hours a month by aircraft', head: ['Month', 'Hours'], columns: months((i) => [i % 3, (i * 2) % 5]), series: ['Example Twinjet', 'Example Prop', 'Example Trijet Long Range', 'Other types'], ticks: ticks(' h', 0, 10, 20) }],
  ],
  few: [
    ['one', { label: 'Flights a week', head: ['Week', 'Flights'], columns: weeks.slice(-1), marked: { id: 'w9', text: 'this week' } }],
    ['nothing but a week without a flight', { label: 'Flights a week', head: ['Week', 'Flights'], columns: [weeks[6], { ...weeks[6], id: 'x', value: null, figure: 'Not recorded' }], none: 'not recorded' }],
    ['none', { label: 'Flights a week', head: ['Week', 'Flights'], columns: [], empty: 'Your first flight shows here.' }],
  ],
};
export const views = Object.keys(VIEWS);

export default function Scene({ view = 'rows' }: { view?: string }) {
  return (
    <div style={{ display: 'grid', gap: 16, maxWidth: 760, padding: '16px 24px' }}>
      {VIEWS[view].map(([name, bars]) => <State name={name} key={name}><div style={{ width: '100%' }}><Bars {...bars} /></div></State>)}
    </div>
  );
}

export function check(view = 'rows'): string[] {
  const wrong = apart(), charts = [...document.querySelectorAll('svg.wl-chart')];
  if (charts.length !== VIEWS[view].filter(([, bars]) => 'columns' in bars && bars.columns.length).length) wrong.push(`${charts.length} charts are drawn`);
  for (const chart of charts) {
    const room = chart.getBoundingClientRect(), all = [...chart.querySelectorAll('.wl-chart__bar')].map((b) => b.getBoundingClientRect());
    if (all.some((b) => b.left < room.left || b.right > room.right || b.top < room.top || b.bottom > room.bottom)) wrong.push('a column stands outside of the chart');
    if ([...chart.querySelectorAll('text')].some((t) => { const w = t.getBoundingClientRect(); return all.some((b) => Math.min(w.right, b.right) - Math.max(w.left, b.left) > 1 && Math.min(w.bottom, b.bottom) - Math.max(w.top, b.top) > 4); })) wrong.push('a number stands on a column');
    if (all.some((b) => b.width < 6)) wrong.push('a column is too narrow to see');
  }
  for (const bars of document.querySelectorAll('.wl-bars')) {
    if ([...bars.querySelectorAll('.wl-bars__bar')].some((b) => b.getBoundingClientRect().width < 60)) wrong.push('the bars have no room');
    for (const r of bars.querySelectorAll('.wl-bars__row')) if (r.scrollWidth > r.clientWidth + 1) wrong.push(`"${r.textContent}" is wider than its row`);
  }
  return wrong;
}
