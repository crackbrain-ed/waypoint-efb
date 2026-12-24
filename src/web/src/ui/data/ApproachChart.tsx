import { Fragment } from 'react';
import { drawApproach, type ApproachWords, type FlownApproach, type Mark } from '../lib/approach.ts';
import { useWidth } from '../lib/width.ts';

export interface ApproachChartProps<R extends string, D extends FlownApproach<R>> {
  approach: D;
  words: ApproachWords<R, D>;
  /** Beside the mark where the gear came down. */
  gearDown: string;
  /** The columns of its table: distance, height, speed, sink rate, flaps, gear. */
  head: readonly [string, string, string, string, string, string];
  /** In the table: the gear, and what was not recorded. */
  gear: { down: string; up: string };
  none: string;
}

const pc = (n: number) => `${n}%`;
const LETTER = 7.2;
/** Before it is measured every word has room. */
const USUAL = 1000;

/** One approach from 10 nm to the touchdown in four lanes: height, speed, sink rate, and flaps with the gear. A word without room stands under the chart. */
export function ApproachChart<R extends string, D extends FlownApproach<R>>({ approach, words, gearDown, head, gear, none }: ApproachChartProps<R, D>) {
  const [place, measured] = useWidth<HTMLDivElement>(), width = measured || USUAL, chart = drawApproach<R, D>(approach, words);
  const fits = (x: number, dx: number, text: string, anchor?: string) => {
    const at = (x / 100) * width + dx, long = text.length * LETTER;
    return anchor === 'end' ? at - long >= 0 && at <= width : at + long <= width;
  };
  const whole = (n: Mark) => fits(n.x, n.dx ?? 0, `${n.num ?? ''}${n.text}`, n.anchor);
  const tight = chart.notes.filter((n) => !whole(n)), points = approach.approach?.points ?? [];
  const cell = (value: number | null, say: (n: string) => string) => (value === null ? none : say(words.number(value)));
  return (
    <div>
      <div className="wl-approach-chart" ref={place} role="img" aria-label={chart.label}>
        <svg className="wl-chart wl-approach-chart__lanes" aria-hidden="true">
          {[...chart.axis, ...chart.grid].map((y) => <line className="wl-chart__grid" x1="0" x2="100%" y1={pc(y)} y2={pc(y)} key={y} />)}
          {chart.gates.map((g) => <line className="wl-approach-chart__gate" x1={pc(g.x)} x2={pc(g.x)} y1="4%" y2="95%" key={g.label} />)}
          <svg width="100%" height="100%" viewBox="0 0 1000 100" preserveAspectRatio="none">
            {(['height', 'speed', 'sink'] as const).map((lane) => chart[lane] && <path className={`wl-approach-chart__${lane}`} d={chart[lane]} vectorEffect="non-scaling-stroke" key={lane} />)}
          </svg>
          {chart.segments.map((s) => (
            <Fragment key={s.x}>
              <rect className="wl-approach-chart__flaps" x={pc(s.x)} y="89%" width={pc(s.width)} height="6%" />
              {s.name && (s.width / 100) * width > s.name.length * LETTER + 16 && <text className="wl-chart__word wl-chart__word--strong" x={pc(s.x)} y="92%" dx="8" dy="5">{s.name}</text>}
            </Fragment>
          ))}
          {chart.gear && <svg x={pc(chart.gear.x)} y={pc(chart.gear.y)} overflow="visible"><path className="wl-approach-chart__gear" d="M0-1-5-9H5Z" /></svg>}
          {chart.gear && <text className="wl-chart__word wl-chart__word--strong" x={pc(chart.gear.x)} y={pc(chart.gear.y)} dx="9" dy="-4">{gearDown}</text>}
          {chart.ticks.map((t) => <text className="wl-chart__word" x={pc(t.x)} y={pc(t.y)} dy={t.dy} textAnchor={t.anchor as 'start'} key={`${t.text}${t.y}`}>{t.text}</text>)}
          {chart.lanes.map((l) => <text className="wl-chart__word wl-chart__word--strong" x={pc(l.x)} y={pc(l.y)} dy={l.dy} key={l.text}>{l.text}</text>)}
          {chart.gates.map((g) => <text className="wl-chart__word" x={pc(g.x)} y="0" dy="12" textAnchor="middle" key={g.label}>{g.label}</text>)}
          {chart.dots.map((d, i) => <circle className="wl-approach-chart__point" cx={pc(d.x)} cy={pc(d.y)} r="4" key={i} />)}
          {chart.notes.map((n, i) => (whole(n) || n.num) && (
            <text className="wl-chart__word" x={pc(n.x)} y={pc(n.y)} dx={n.dx} dy={n.dy} textAnchor={n.anchor as 'start'} key={i}>
              {n.num && <tspan className="wl-chart__word--strong">{n.num}</tspan>}{whole(n) && n.text}
            </text>
          ))}
        </svg>
      </div>
      {tight.length > 0 && (
        <ul className="wl-approach-chart__notes">
          {tight.map((n, i) => <li key={i}><b>{[n.lane, n.gate].filter(Boolean).join(', ')}</b> {n.num}{n.text}</li>)}
        </ul>
      )}
      {points.length > 0 && (
        <table className="wl-said">
          <caption>{chart.label}</caption>
          <thead><tr>{head.map((text) => <th scope="col" key={text}>{text}</th>)}</tr></thead>
          <tbody>
            {points.map((p) => (
              <tr key={p.distanceNm}>
                <th scope="row">{words.nm(p.distanceNm.toFixed(1))}</th><td>{cell(p.heightFt, words.ft)}</td><td>{cell(p.speedKt, words.kt)}</td><td>{cell(p.sinkFpm, words.fpm)}</td>
                <td>{p.flaps === null ? none : words.flaps(p.flaps)}</td><td>{p.gearDown === null ? none : p.gearDown ? gear.down : gear.up}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </div>
  );
}
