import { Fragment } from 'react';
import { drawApproach, type ApproachWords, type FlownApproach } from '../lib/approach.ts';
import { useWidth } from '../lib/width.ts';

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

const pc = (n: number) => `${n}%`;
const LETTER = 7.2;
/** Before it is measured every word has room. */
const USUAL = 1000;
/** The two heights the chart is drawn in, on a phone and else. */
const LOW = 360, HIGH = 440;
interface Box { left: number; right: number; top: number; bottom: number }

/** One approach from 10 nm to the touchdown in four lanes: height, speed, sink rate, and flaps with the gear. A word without room stands under the chart. */
export function ApproachChart<R extends string, D extends FlownApproach<R>>({ approach, words, legend, gearDown, head, gear, none }: ApproachChartProps<R, D>) {
  const [place, measured] = useWidth<HTMLDivElement>(), width = measured || USUAL, chart = drawApproach<R, D>(approach, words);
  const height = width <= 700 ? LOW : HIGH, taken: Box[] = [];
  /** Takes the room of a word; false where it would stand on another one or outside. */
  const room = (t: { x: number; y: number; dx?: number; dy?: number; anchor?: string }, text: string) => {
    const at = (t.x / 100) * width + (t.dx ?? 0), base = (t.y / 100) * height + (t.dy ?? 0), long = text.length * LETTER;
    const left = t.anchor === 'end' ? at - long : t.anchor === 'middle' ? at - long / 2 : at, box = { left, right: left + long, top: base - 11, bottom: base + 3 };
    if (box.left < -2 || box.right > width + 2 || taken.some((b) => box.left < b.right + 2 && b.left < box.right + 2 && box.top < b.bottom && b.top < box.bottom)) return false;
    taken.push(box);
    return true;
  };
  const named = chart.segments.filter((s) => s.name && (s.width / 100) * width > s.name.length * LETTER + 16);
  // The words of the axes come first, then what belongs to a place, then the notes beside the points.
  for (const l of chart.lanes) room(l, l.text);
  for (const s of named) room({ x: s.x, y: 92, dx: 8, dy: 5 }, s.name!);
  if (chart.gear) room({ ...chart.gear, dx: 9, dy: -4 }, gearDown);
  const ticks = [...chart.ticks].reverse().filter((t) => room(t, t.text));
  const notes = chart.notes.map((n) => { const all = `${n.num ?? ''}${n.text}`, whole = room(n, all); return { ...n, whole, part: !whole && !!n.num && room(n, n.num) }; });
  // What has no room in the chart stands under it, so a phone has every word too.
  const tight = [...notes.filter((n) => !n.whole).map((n) => ({ about: [n.lane, n.gate].filter(Boolean).join(', '), text: `${n.num ?? ''}${n.text}`, quiet: n.quiet })),
    ...chart.segments.filter((s) => s.name && !named.includes(s)).map((s) => ({ about: words.lanes.configuration, text: s.name!, quiet: false }))], points = approach.approach?.points ?? [];
  const cell = (value: number | null, say: (n: string) => string) => (value === null ? none : say(words.number(value)));
  return (
    <div>
      <div className="wl-approach-chart" ref={place} role="img" aria-label={chart.label}>
        <svg className="wl-approach-chart__lanes" aria-hidden="true">
          {[...chart.axis, ...chart.grid].map((y) => <line className="wl-chart__grid" x1="0" x2="100%" y1={pc(y)} y2={pc(y)} key={y} />)}
          {chart.gates.map((g) => <line className="wl-approach-chart__gate" x1={pc(g.x)} x2={pc(g.x)} y1="4%" y2="95%" key={g.label} />)}
          <svg width="100%" height="100%" viewBox="0 0 1000 100" preserveAspectRatio="none">
            {(['height', 'speed', 'sink'] as const).map((lane) => chart[lane] && <path className={`wl-approach-chart__${lane}`} d={chart[lane]} vectorEffect="non-scaling-stroke" key={lane} />)}
          </svg>
          {chart.segments.map((s) => (
            <Fragment key={s.x}>
              <rect className="wl-approach-chart__flaps" x={pc(s.x)} y="89%" width={pc(s.width)} height="6%" />
              {named.includes(s) && <text className="wl-chart__word wl-chart__word--strong" x={pc(s.x)} y="92%" dx="8" dy="5">{s.name}</text>}
            </Fragment>
          ))}
          {chart.gear && <svg x={pc(chart.gear.x)} y={pc(chart.gear.y)} overflow="visible"><path className="wl-approach-chart__gear" d="M0-1-5-9H5Z" /></svg>}
          {chart.gear && <text className="wl-chart__word wl-chart__word--strong" x={pc(chart.gear.x)} y={pc(chart.gear.y)} dx="9" dy="-4">{gearDown}</text>}
          {ticks.map((t) => <text className="wl-chart__word wl-approach-chart__word" x={pc(t.x)} y={pc(t.y)} dy={t.dy} textAnchor={t.anchor as 'start'} key={`${t.text}${t.y}`}>{t.text}</text>)}
          {chart.lanes.map((l) => <text className="wl-chart__word wl-chart__word--strong" x={pc(l.x)} y={pc(l.y)} dy={l.dy} key={l.text}>{l.text}</text>)}
          {chart.gates.map((g) => <text className="wl-chart__word" x={pc(g.x)} y="0" dy="12" textAnchor="middle" key={g.label}>{g.label}</text>)}
          {chart.dots.map((d, i) => <circle className="wl-approach-chart__point" cx={pc(d.x)} cy={pc(d.y)} r="4" key={i} />)}
          {notes.map((n, i) => (n.whole || n.part) && (
            <text className="wl-approach-chart__word wl-approach-chart__note" data-quiet={n.quiet || undefined} x={pc(n.x)} y={pc(n.y)} dx={n.dx} dy={n.dy} textAnchor={n.anchor as 'start'} key={i}>
              {n.num && <tspan className="wl-chart__word--strong">{n.num}</tspan>}{n.whole && n.text}
            </text>
          ))}
        </svg>
      </div>
      <ul className="wl-approach-chart__legend">
        <li className="wl-approach-chart__key"><svg className="wl-approach-chart__swatch" viewBox="0 0 24 16" aria-hidden="true"><path className="wl-approach-chart__height" d="M1 8H23" /></svg>{legend.flown}</li>
        <li className="wl-approach-chart__key"><svg className="wl-approach-chart__swatch" viewBox="0 0 24 16" aria-hidden="true"><circle className="wl-approach-chart__point" cx="12" cy="8" r="4" /></svg>{legend.atGate}</li>
        <li className="wl-approach-chart__key"><svg className="wl-approach-chart__swatch" viewBox="0 0 24 16" aria-hidden="true"><path className="wl-approach-chart__gate" d="M12 0V16" /></svg>{legend.gate}</li>
      </ul>
      {tight.length > 0 && (
        <ul className="wl-approach-chart__notes">
          {tight.map((n, i) => <li className="wl-approach-chart__note" data-quiet={n.quiet || undefined} key={i}><b>{n.about}</b> {n.text}</li>)}
        </ul>
      )}
      {points.length > 0 && (
        <div className="wl-said"><table>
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
        </table></div>
      )}
    </div>
  );
}
