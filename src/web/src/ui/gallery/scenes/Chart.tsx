import { xAt, yAt, type Box } from '../../lib/chart.ts';
import { Band, Chart, ChartKey, Dot, FootWords, Line, SideWords, sideOf, type Sign } from '../../data/Chart.tsx';
import { apart } from '../apart.ts';
import { State } from '../State.tsx';

// A chart of its own, as another one is written: data in, shapes out, with the parts of ui/data/Chart.tsx.
interface Day { id: string; name: string; rate: number | null }
interface Data { days: readonly Day[]; before?: readonly number[]; words: readonly { at: number; text: string }[]; none: string }
const SCALE = { from: 0, to: 400 }, GOOD = { from: 100, to: 250 };
const edges = ({ words }: Data) => ({ left: sideOf(words.map((w) => w.text)), bottom: 34 });
const table = ({ days, none }: Data) => ({ head: ['Day', 'Rate'], rows: days.map((d) => ({ id: d.id, cells: [d.name, d.rate === null ? none : `${d.rate} ft/min`] })) });
const lately = (data: Data) => ({ ...data, days: data.days.slice(-10), before: data.before?.slice(-10) });
function draw({ days, before = [], words }: Data, box: Box) {
  const n = days.length, at = (rate: number | null, i: number) => (rate === null ? null : { x: xAt(i, n, box), y: yAt(rate, SCALE, box) });
  const spots = days.map((d, i) => at(d.rate, i));
  return (
    <>
      <Band box={box} scale={SCALE} {...GOOD} />
      <SideWords box={box} scale={SCALE} words={words} lines />
      <Line points={before.map(at)} quiet />
      <Line points={spots} />
      {days.map((d, i) => (
        <Dot x={xAt(i, n, box)} y={spots[i]?.y ?? box.bottom + 8} sign={d.rate === null ? 'none' : d.rate >= GOOD.from && d.rate <= GOOD.to ? 'in' : 'out'} newest={i === n - 1} key={d.id} />
      ))}
      {/* The newest asks first, so on a phone the older days give way. */}
      <FootWords box={box} words={days.map((d, i) => ({ x: xAt(i, n, box), text: d.name, strong: i === n - 1 })).reverse()} />
    </>
  );
}
const RATES = [180, 210, 160, 270, 140, 120, 240, 110, 190, null, 200, 220, 320, 150, 140, 170];
const days = (rates: readonly (number | null)[], name = (i: number) => `${i + 1} Nov`): Day[] => rates.map((rate, i) => ({ id: `d${i}`, name: name(i), rate }));
const SIDE = [0, 200, 400].map((at) => ({ at, text: `${at}` }));
const SIGNS: { sign: Sign; text: string }[] = [{ sign: 'in', text: 'in your band' }, { sign: 'out', text: 'not in it' }, { sign: 'none', text: 'not recorded' }, { sign: 'newest', text: 'the newest' }, { sign: 'line', text: 'the rate' }, { sign: 'band', text: 'your band' }];
const frame = { label: 'The rate at touchdown of your last landings', draw, table, edges, short: lately };
const of = (rates: readonly (number | null)[]): Data => ({ days: days(rates), words: SIDE, none: 'Not recorded' });

export const views = ['full', 'few', 'long'];

export default function Scene({ view = 'full' }: { view?: string }) {
  return (
    <div style={{ display: 'grid', gap: 12, maxWidth: 1160, padding: '16px 24px' }}>
      {view === 'full' && <State name="a gap, two outside of the band, and the flights before in a muted line"><div style={{ width: '100%' }}><Chart {...frame} data={{ ...of(RATES), before: RATES.map((_, i) => 230 + 40 * Math.sin(i)) }} signs={SIGNS} /></div></State>}
      {view === 'few' && [['two points', [180, 270]], ['one point: no line', [180]]].map(([name, rates]) => (
        <State name={name as string} key={name as string}><div style={{ width: '100%' }}><Chart {...frame} data={of(rates as number[])} /></div></State>
      ))}
      {view === 'few' && <State name="none"><Chart {...frame} data={of([])} empty="Your first landing shows here." /></State>}
      {view === 'long' && (
        <State name="long words: what has no room is left out, and stands in the table">
          <div style={{ width: '100%' }}><Chart {...frame} data={{ ...of(RATES), days: days(RATES, (i) => `Example Twinjet Long Range ${i + 1}`), words: [{ at: 40, text: 'very gentle' }, { at: 175, text: 'as you like it' }, { at: 340, text: 'more than that' }] }} /></div>
          <ChartKey signs={[{ sign: 'in', text: 'in the band that you have set for yourself' }, { sign: 'out', text: 'on the other side of what you have set for yourself' }]} />
        </State>
      )}
    </div>
  );
}

export function check(view = 'full'): string[] {
  const wrong = apart(), lines = document.querySelectorAll('.wl-chart .wl-chart__line:not([data-quiet])').length;
  if (lines !== { full: 2, few: 1, long: 2 }[view]) wrong.push(`${lines} lines`);
  for (const chart of document.querySelectorAll('svg.wl-chart')) {
    const room = chart.getBoundingClientRect();
    for (const dot of chart.querySelectorAll('circle')) { const at = dot.getBoundingClientRect(); if (at.left < room.left || at.right > room.right || at.bottom > room.bottom + 1) wrong.push('a point stands outside of the chart'); }
    if (!chart.closest('div')!.parentElement!.querySelector('table')) wrong.push('a chart has no table');
  }
  return wrong;
}
