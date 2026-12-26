import { Fragment } from 'react';
import { drawApproach, type ApproachDrawing, type ApproachWords, type FlownApproach } from '../lib/approach.ts';
import { freeRoom, linePath, runs, wordWidth, type Box } from '../lib/chart.ts';
import { Chart, type Signs, type Table } from './Chart.tsx';

export interface ApproachChartProps<R extends string, D extends FlownApproach<R>> {
  approach: D;
  words: ApproachWords<R, D>;
  /** What the line, the points and the lines down are. */
  legend: { flown: string; atGate: string; gate: string };
  /** Beside the mark where the gear came down. */
  gearDown: string;
  /** The columns of its table: distance, height, speed, sink rate, flaps, gear. */
  head: readonly [string, string, string, string, string, string];
  /** In the table: the gear, and what was not recorded. */
  gear: { down: string; up: string };
  none: string;
}

const LANES = ['height', 'speed', 'sink'] as const;
/** What is drawn, all of it plain: where each thing stands in percent, its words, and the table. */
interface Data extends Omit<ApproachDrawing, 'area' | (typeof LANES)[number]> { gearDown: string; configuration: string; table: Table }

/** Lower on a phone. */
const high = (width: number) => (width <= 700 ? 364 : 444);
const edges = () => ({ top: 0, bottom: 4 });
const tableOf = (data: Data) => data.table;

/** Which words have room. The words of the axes come first, then what belongs to a place, then the notes beside the points. */
function placed(chart: Data, box: Box) {
  const free = freeRoom(box.width), at = (p: { x: number; y: number }) => ({ x: (p.x / 100) * box.width, y: (p.y / 100) * box.bottom });
  const word = <T extends { x: number; y: number; dx?: number; dy?: number }>(t: T) => { const p = at(t); return { ...t, x: p.x + (t.dx ?? 0), y: p.y + (t.dy ?? 0) }; };
  const lanes = chart.lanes.map(word), segments = chart.segments.map((s) => ({ ...s, x: at({ x: s.x, y: 0 }).x, width: (s.width / 100) * box.width, y: 0.92 * box.bottom + 5 }));
  for (const l of lanes) free(l, l.text);
  const named = segments.filter((s) => s.name && s.width > wordWidth(s.name) + 16);
  for (const s of named) free({ x: s.x + 8, y: s.y }, s.name!);
  const gear = chart.gear && at(chart.gear);
  if (gear) free({ x: gear.x + 9, y: gear.y - 4 }, chart.gearDown);
  const ticks = chart.ticks.map(word).reverse().filter((t) => free(t, t.text));
  const notes = chart.notes.map(word).map((n) => { const all = `${n.num ?? ''}${n.text}`, whole = free(n, all); return { ...n, all, whole, part: !whole && !!n.num && free(n, n.num) }; });
  return { at, lanes, segments, named, gear, ticks, notes };
}

function draw(chart: Data, box: Box) {
  const { at, lanes, segments, named, gear, ticks, notes } = placed(chart, box);
  return (
    <>
      {[...chart.axis, ...chart.grid].map((y) => <line className="wl-chart__grid" x1="0" x2={box.width} y1={at({ x: 0, y }).y} y2={at({ x: 0, y }).y} key={y} />)}
      {chart.gates.map((g) => <line className="wl-approach-chart__gate" x1={at({ x: g.x, y: 0 }).x} x2={at({ x: g.x, y: 0 }).x} y1={0.04 * box.bottom} y2={0.95 * box.bottom} key={g.label} />)}
      {LANES.map((lane) => runs(chart.lines[lane]).map((run, i) => <path className={`wl-approach-chart__${lane}`} d={linePath(run.map(at), 1) ?? undefined} key={`${lane}${i}`} />))}
      {segments.map((s) => (
        <Fragment key={s.x}>
          <rect className="wl-approach-chart__flaps" x={s.x} y={0.89 * box.bottom} width={s.width} height={0.06 * box.bottom} />
          {named.includes(s) && <text className="wl-chart__word wl-chart__word--strong" x={s.x + 8} y={s.y}>{s.name}</text>}
        </Fragment>
      ))}
      {gear && <path className="wl-approach-chart__gear" d={`M${gear.x} ${gear.y - 1}l-5-8h10z`} />}
      {gear && <text className="wl-chart__word wl-chart__word--strong" x={gear.x + 9} y={gear.y - 4}>{chart.gearDown}</text>}
      {ticks.map((t) => <text className="wl-chart__word wl-approach-chart__word" x={t.x} y={t.y} textAnchor={t.anchor as 'start'} key={`${t.text}${t.y}`}>{t.text}</text>)}
      {lanes.map((l) => <text className="wl-chart__word wl-chart__word--strong" x={l.x} y={l.y} key={l.text}>{l.text}</text>)}
      {chart.gates.map((g) => <text className="wl-chart__word" x={at({ x: g.x, y: 0 }).x} y="12" textAnchor="middle" key={g.label}>{g.label}</text>)}
      {chart.dots.map((d, i) => <circle className="wl-approach-chart__point" cx={at(d).x} cy={at(d).y} r="4" key={i} />)}
      {notes.map((n, i) => (n.whole || n.part) && (
        <text className="wl-approach-chart__word wl-approach-chart__note" data-quiet={n.quiet || undefined} x={n.x} y={n.y} textAnchor={n.anchor as 'start'} key={i}>
          {n.num && <tspan className="wl-chart__word--strong">{n.num}</tspan>}{n.whole && n.text}
        </text>
      ))}
    </>
  );
}

/** What has no room in the chart stands under it, so a phone has every word too. */
function under(chart: Data, box: Box) {
  const { segments, named, notes } = placed(chart, box);
  const tight = [...notes.filter((n) => !n.whole).map((n) => ({ about: [n.lane, n.gate].filter(Boolean).join(', '), text: n.all, quiet: n.quiet })),
    ...segments.filter((s) => s.name && !named.includes(s)).map((s) => ({ about: chart.configuration, text: s.name!, quiet: false }))];
  return tight.length > 0 && (
    <ul className="wl-approach-chart__notes">
      {tight.map((n, i) => <li className="wl-approach-chart__note" data-quiet={n.quiet || undefined} key={i}><b>{n.about}</b> {n.text}</li>)}
    </ul>
  );
}

const signsOf = (legend: { flown: string; atGate: string; gate: string }): Signs => [
  { kind: 'line', text: legend.flown }, { kind: { drawn: <circle className="wl-approach-chart__point" cx="12" cy="8" r="4" />, air: 6 }, text: legend.atGate },
  { kind: { drawn: <path className="wl-approach-chart__gate" d="M12 0V16" />, air: 10 }, text: legend.gate },
];

/** One approach from 10 nm to the touchdown in four lanes: height, speed, sink rate, and flaps with the gear. */
export function ApproachChart<R extends string, D extends FlownApproach<R>>({ approach, words, legend, gearDown, head, gear, none }: ApproachChartProps<R, D>) {
  const { area: _, height: __, speed: ___, sink: ____, ...drawn } = drawApproach<R, D>(approach, words);
  const cell = (value: number | null, say: (n: string) => string) => (value === null ? none : say(words.number(value)));
  const rows = (approach.approach?.points ?? []).map((p) => ({
    id: `${p.distanceNm}`, cells: [words.nm(p.distanceNm.toFixed(1)), cell(p.heightFt, words.ft), cell(p.speedKt, words.kt), cell(p.sinkFpm, words.fpm),
      p.flaps === null ? none : words.flaps(p.flaps), p.gearDown === null ? none : p.gearDown ? gear.down : gear.up],
  }));
  // Why something is not drawn is a row too: in the drawing nobody hears it.
  const why = drawn.notes.filter((n) => n.quiet).map((n) => ({ id: `${n.lane}, ${n.text}`, cells: [n.lane, n.text] }));
  return <Chart label={drawn.label} data={{ ...drawn, gearDown, configuration: words.lanes.configuration, table: { head, rows: [...rows, ...why] } }} draw={draw} under={under} table={tableOf} edges={edges} height={high} signs={signsOf(legend)} />;
}
