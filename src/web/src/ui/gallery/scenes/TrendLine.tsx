import { useState } from 'react';
import { TrendLine, type TrendLineProps, type TrendPoint } from '../../data/TrendLine.tsx';
import { everyG, everyRate, LANDINGS, LAST20, landings, last20, scores } from '../recorded.ts';
import { apart } from '../apart.ts';
import { State } from '../State.tsx';

type Shown = Omit<TrendLineProps, 'value' | 'onPick' | 'onOpen'>;
const two = landings.slice(12, 14), one = landings.slice(11, 13), long = (points: TrendPoint[]) => points.map((p) => ({ ...p, name: `${p.name}, in the evening` }));
const flights: Shown = { ...LANDINGS, points: landings };
/** One harder than the scale, and the limit of its type then has its word. */
const hard = last20([4, 5, 17]).map((p, i) => (i === 15 ? { ...p, value: 2.31, inBand: false, figure: '2.31 G', said: `${p.name}: 2.31 G, hard, 610 ft/min.` } : p));
const VIEWS: Record<string, [name: string, shown: Shown, chosen: string][]> = {
  newest: [['the last 20, ten on a phone', flights, 'f13']],
  firm: [['a firm one is chosen: hollow, not red', flights, 'f14']],
  gap: [['one that was not recorded is chosen: the line has a gap', flights, 'f11']],
  few: [['two landings', { ...LANDINGS, points: two }, 'f13'], ['one landing: no line', { ...LANDINGS, points: one }, 'f12']],
  focus: [['reached by a key', flights, 'f16']],
  last20: [['with the gates and the score', { ...LAST20, points: last20() }, 'f19']],
  noG: [['three without G stand in their own row; one was hard', { ...LAST20, points: hard, signs: { ...LAST20.signs, in: 'soft, good or in your band, stable', out: 'firm, hard or not in it, not yet stable' } }, 'f17']],
  dots: [['every landing in G', everyG, 'e47'], ['in ft/min, with a goal', everyRate, 'e14']],
  scores: [['landing and flight score', { ...scores }, 'f19'], ['long words', { ...LANDINGS, band: { from: 1.2, to: 1.5, text: 'as good as it gets on this aircraft, from 1.2 to 1.5 G' }, points: long(landings) }, 'f19']],
};
export const views = Object.keys(VIEWS);
export const keys = { focus: ['Tab'] };

function Chosen({ shown, at }: { shown: Shown; at: string }) {
  const [value, setValue] = useState(at);
  return <div style={{ width: '100%' }}><TrendLine {...shown} value={value} onPick={setValue} onOpen={() => {}} /></div>;
}
export default function Scene({ view = 'newest' }: { view?: string }) {
  return (
    <div style={{ display: 'grid', gap: 16, maxWidth: ['last20', 'noG', 'dots', 'scores'].includes(view) ? 740 : 1160, padding: '16px 24px' }}>
      {VIEWS[view].map(([name, shown, at]) => <State name={name} key={name}><Chosen shown={shown} at={at} /></State>)}
    </div>
  );
}

/** How many points and pieces of a line stand in the first chart of a view: of the last 20, and of the ten that a phone has. */
const COUNT: Record<string, [points: number, lines: number, phone: [number, number]]> = { few: [2, 1, [2, 1]], last20: [60, 2, [30, 1]], noG: [60, 4, [30, 2]], dots: [48, 0, [48, 0]], scores: [2, 2, [2, 2]] };
export function check(view = 'newest'): string[] {
  const wrong = apart(), charts = [...document.querySelectorAll('svg.wl-chart')], phone = innerWidth <= 560, [full, pieces, ten] = COUNT[view] ?? [20, 2, [10, 1]], [points, lines] = phone ? ten : [full, pieces];
  const drawn = VIEWS[view].filter(([, shown]) => shown.points.filter((p) => p.value !== null || p.other).length > 1).length;
  if (charts.length !== drawn) wrong.push(`${charts.length} charts are drawn`);
  const count = (what: string) => charts[0]?.querySelectorAll(what).length;
  // Of the last ten the first stands alone before the gap: a point without a line.
  if (count('.wl-chart__line:not([data-quiet], [data-dash])') !== lines) wrong.push(`${count('.wl-chart__line:not([data-quiet], [data-dash])')} pieces of the line`);
  if (count('.wl-chart__dot:not([data-chosen])') !== points) wrong.push(`${count('.wl-chart__dot:not([data-chosen])')} points`);
  for (const chart of charts) {
    const room = chart.getBoundingClientRect();
    if ([...chart.querySelectorAll('circle, .wl-chart__best')].some((d) => { const at = d.getBoundingClientRect(); return at.left < room.left - 1 || at.right > room.right + 1 || at.top < room.top - 1 || at.bottom > room.bottom + 1; })) wrong.push('a point stands outside of the chart');
  }
  if (view === 'focus' && !document.activeElement?.matches('.wl-chart__place')) wrong.push('the keys do not reach the line');
  return wrong;
}
