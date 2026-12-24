// The design's charts: a plot, a legend that names every series, and patterns so none is told apart by colour alone.
import { useId, type ReactNode } from 'react';
import { monthWord } from '../insights.ts';
import { axis, linePath, project, xAt, yAt, type Point, type Scale } from '../ui/lib/insightsCharts.ts';
import type { Band, Insights, ScorePoint, TrendPoint } from '../state.ts';

const pc = (n: number) => `${+n.toFixed(2)}%`;

export interface Key { label: string; swatch: ReactNode }

/** `box` is for a chart drawn at its own size, which shrinks to fit; the others are placed in percent. */
export function Figure({ label, size = '', keys = [], caption, box, children }: {
  label: string; size?: string; keys?: Key[]; caption?: string; box?: [number, number]; children: ReactNode;
}) {
  return (
    <figure className={`wp-chart${size}`}>
      <div className="wp-chart__plot">
        <svg className="wp-chart__svg" role="img" aria-label={label} viewBox={box && `0 0 ${box[0]} ${box[1]}`}
          width={box?.[0] ?? '100%'} height={box?.[1] ?? '100%'} focusable="false">{children}</svg>
      </div>
      {keys.length > 0 && (
        <ul className="wp-legend">
          {keys.map((key) => (
            <li className="wp-legend__item" key={key.label}>
              <svg className="wp-legend__swatch" viewBox="0 0 24 16" aria-hidden="true" focusable="false">{key.swatch}</svg>{key.label}
            </li>
          ))}
        </ul>
      )}
      {caption && <figcaption className="wp-chart__caption">{caption}</figcaption>}
    </figure>
  );
}

export const dotKey = (kind = 'solid') => <circle className="wp-chart__dot" data-kind={kind} cx="12" cy="8" r={kind === 'now' ? 4.5 : 3.5} />;
export const lineKey = (kind = 'median') => <path className="wp-chart__line" data-kind={kind} d="M1 8H23" />;
const DIAMOND = 'M0-5.5 5.5 0 0 5.5-5.5 0Z';
const bandKey = <><rect className="wp-chart__band" x="1" y="2" width="22" height="12" /><path className="wp-chart__band-edge" d="M1 2H23M1 14H23" /></>;
export const barKey = (className: string, series: number, fill?: string, kind?: string) =>
  <rect className={className} data-series={series + 1} data-kind={kind} x="3" y="2" width="18" height="12" fill={fill} />;

/** Grid lines with their numbers, and the baseline. */
function Grid({ scale }: { scale: Scale }) {
  return (
    <>
      {scale.ticks.map((tick) => (
        <g key={tick}>
          <line className={tick === scale.from ? 'wp-chart__axis' : 'wp-chart__grid'} x1="6%" x2="96%" y1={pc(yAt(tick, scale))} y2={pc(yAt(tick, scale))} />
          <text className="wp-chart__tick" x="4%" y={pc(yAt(tick, scale))} textAnchor="end">{tick}</text>
        </g>
      ))}
    </>
  );
}

function Line({ points, kind }: { points: (Point | null)[]; kind: 'median' | 'dash' }) {
  const d = linePath(points);
  if (!d) return null;
  return (
    <svg className="wp-chart__lines" x="0" y="0" width="100%" height="100%" viewBox="0 0 1000 100" preserveAspectRatio="none">
      <path className="wp-chart__line" data-kind={kind} d={d} vectorEffect="non-scaling-stroke" />
    </svg>
  );
}

const diamond = (className: string, x: number, y: number) =>
  <svg className={className} x={pc(x)} y={pc(y)} overflow="visible"><path className="wp-chart__mark" d="M0 -5 L5 0 L0 5 L-5 0 Z" /></svg>;

/** From 70 while every score is there or above, so the plot is spent on the scores; lower in tens when one is not. */
export function scoreAxis(values: number[]): Scale {
  const low = values.length ? Math.min(...values) : 70;
  const from = low >= 70 ? 70 : Math.max(0, Math.floor(low / 10) * 10);
  return axis([], from >= 50 ? 10 : 20, from, 100);
}

export function ScoreChart({ points, label }: { points: ScorePoint[]; label: string }) {
  const scale = scoreAxis(points.flatMap((p) => [p.landing, p.flight, p.median]).filter((v): v is number => v !== null));
  const at = (i: number, v: number | null) => (v === null ? null : { x: xAt(i, points.length), y: yAt(v, scale) });
  return (
    <Figure size=" wp-chart--lg wp-chart--grow" label={label} keys={[
      { label: 'Landing score', swatch: dotKey() },
      { label: 'Its rolling median, last 5', swatch: lineKey() },
      { label: 'Flight score', swatch: <><path className="wp-chart__mark" transform="translate(12 8)" d={DIAMOND} />{lineKey('dash')}</> },
      { label: 'The latest', swatch: dotKey('now') },
    ]}>
      <Grid scale={scale} />
      <Line points={points.map((p, i) => at(i, p.median))} kind="median" />
      <Line points={points.map((p, i) => at(i, p.flight))} kind="dash" />
      {points.map((p, i) => (
        <g key={p.id}>
          {p.flight !== null && diamond('wp-chart__flight', at(i, p.flight)!.x, at(i, p.flight)!.y)}
          {p.landing !== null && <circle className="wp-chart__dot" data-kind="solid" cx={pc(at(i, p.landing)!.x)} cy={pc(at(i, p.landing)!.y)} r="4" />}
          {p.landing !== null && i === points.length - 1 && <circle className="wp-chart__dot" data-kind="now" cx={pc(at(i, p.landing)!.x)} cy={pc(at(i, p.landing)!.y)} r="8" />}
        </g>
      ))}
    </Figure>
  );
}

function BandMarks({ band, scale, label }: { band: Band; scale: Scale; label: string }) {
  const [top, bottom] = [yAt(band.to, scale), yAt(band.from, scale)];
  return (
    <>
      <rect className="wp-chart__band" x="6%" width="90%" y={pc(top)} height={pc(bottom - top)} />
      <line className="wp-chart__band-edge" x1="6%" x2="96%" y1={pc(top)} y2={pc(top)} />
      <line className="wp-chart__band-edge" x1="6%" x2="96%" y1={pc(bottom)} y2={pc(bottom)} />
      <text className="wp-chart__note wp-chart__note--quiet" x="96%" y={pc(top - 2)} textAnchor="end">{label}</text>
    </>
  );
}

/** A dot per landing over the healthy band, the rolling median, the best score as a star and the latest one ringed. */
export function RateChart({ points, band, goal, label, caption }: {
  points: TrendPoint[]; band: Band; goal?: Band | null; label: string; caption?: string;
}) {
  const scale = axis([...points.map((p) => p.rate), band.to], 100, 0, 400);
  const at = (i: number, v: number) => ({ x: xAt(i, points.length), y: yAt(v, scale) });
  const same = goal && goal.from === band.from && goal.to === band.to;
  // A month is named at its first landing, unless the name before it is too close to be read.
  const months = points.reduce<{ x: number; word: string }[]>((named, p, i) => {
    const last = named.at(-1);
    if (p.date.slice(0, 7) !== points[i - 1]?.date.slice(0, 7) && (!last || xAt(i, points.length) - last.x >= 6)) {
      named.push({ x: xAt(i, points.length), word: monthWord(p.date) });
    }
    return named;
  }, []);
  return (
    <Figure size=" wp-chart--lg" label={label} caption={caption} keys={[
      { label: 'Outside the band', swatch: dotKey() },
      { label: 'In the band', swatch: dotKey('hollow') },
      { label: 'Rolling median, last 10', swatch: lineKey() },
      { label: 'Healthy band', swatch: bandKey },
      { label: 'Best landing score', swatch: <path className="wp-chart__best" transform="translate(12 8)" d="M0-6.5 1.9-2.1 6.6-1.7 3 1.4 4.1 6 0 3.5-4.1 6-3 1.4-6.6-1.7-1.9-2.1Z" /> },
      { label: 'The latest', swatch: dotKey('now') },
    ]}>
      <BandMarks band={band} scale={scale} label={same ? 'Healthy band, and your goal' : 'Healthy band'} />
      <Grid scale={scale} />
      {months.map((m) => <text className="wp-chart__tick wp-chart__tick--words" x={pc(m.x)} y="94%" textAnchor="middle" key={m.x}>{m.word}</text>)}
      {goal && !same && [goal.from, goal.to].map((v) => (
        <g key={v}>
          <line className="wp-chart__gate" x1="6%" x2="96%" y1={pc(yAt(v, scale))} y2={pc(yAt(v, scale))} strokeDasharray="2 6" />
          <text className="wp-chart__note" x="7%" y={pc(yAt(v, scale) - 2)}>{`Goal ${v}`}</text>
        </g>
      ))}
      <Line points={points.map((p, i) => (p.median === null ? null : at(i, p.median)))} kind="median" />
      {points.map((p, i) => (
        <g key={p.id}>
          <circle className="wp-chart__dot" data-kind={p.inBand ? 'hollow' : 'solid'} cx={pc(at(i, p.rate).x)} cy={pc(at(i, p.rate).y)} r="4" />
          {p.latest && <circle className="wp-chart__dot" data-kind="now" cx={pc(at(i, p.rate).x)} cy={pc(at(i, p.rate).y)} r="8" />}
          {/* The tablet's font has no star: there it is the drawing of the legend. */}
          {p.best && (__TABLET__
            ? <svg x={pc(at(i, p.rate).x)} y={pc(at(i, p.rate).y - 4)} overflow="visible"><path className="wp-chart__best" transform="translate(0 -5)" d="M0-6.5 1.9-2.1 6.6-1.7 3 1.4 4.1 6 0 3.5-4.1 6-3 1.4-6.6-1.7-1.9-2.1Z" /></svg>
            : <text className="wp-chart__best" x={pc(at(i, p.rate).x)} y={pc(at(i, p.rate).y - 4)} textAnchor="middle">★</text>)}
        </g>
      ))}
    </Figure>
  );
}

/** Every landing of each type on an axis of its own lane, the median as a diamond. */
export function TypeRates({ types, band, label, caption }: { types: Insights['types']; band: Band; label: string; caption?: string }) {
  const scale = axis([...types.flatMap((t) => t.rates.map((r) => r.rate)), band.to], 100, 0, 400);
  const x = (rate: number) => 20 + (rate / scale.to) * 76;
  const y = (i: number) => 8 + ((i + 0.5) / types.length) * 72;
  return (
    <Figure label={label} caption={caption} keys={[
      { label: 'Outside the band', swatch: dotKey() },
      { label: 'A landing in the band', swatch: dotKey('hollow') },
      { label: 'Median', swatch: <path className="wp-chart__best" transform="translate(12 8)" d={DIAMOND} /> },
      { label: 'Healthy band', swatch: bandKey },
    ]}>
      <rect className="wp-chart__band" x={pc(x(band.from))} width={pc(x(band.to) - x(band.from))} y="4%" height="80%" />
      {scale.ticks.map((tick) => <text className="wp-chart__tick" x={pc(x(tick))} y="94%" textAnchor="middle" key={tick}>{tick}</text>)}
      {types.map((type, i) => (
        <g key={type.key}>
          <text className="wp-chart__note" x="1%" y={pc(y(i))}>{type.name}</text>
          <line className="wp-chart__axis" x1="20%" x2="96%" y1={pc(y(i))} y2={pc(y(i))} />
          {type.rates.map((r, n) => <circle className="wp-chart__dot" data-kind={r.inBand ? 'hollow' : 'solid'} cx={pc(x(r.rate))} cy={pc(y(i))} r="4" key={n} />)}
          {type.rate.value !== null && type.rates.length >= 2 && diamond('wp-chart__median', x(type.rate.value), y(i))}
        </g>
      ))}
    </Figure>
  );
}

/** The airports where the flights' own recordings stood, with an arc per route. No coastline: there is no data for one. */
export function RouteMap({ view, label }: { view: Insights['airports']; label: string }) {
  const home = view.places.find((p) => p.code === view.home) ?? view.places[0];
  const at = project(view.places, home.lon);
  const where = new Map(view.places.map((p, i) => [p.code, at[i]]));
  return (
    <Figure size=" wp-chart--map" label={label} keys={[
      { label: `Home, ${view.home ?? home.code}`, swatch: <circle className="wp-map__airport" data-home cx="12" cy="8" r="6" /> },
      { label: 'Visited', swatch: <circle className="wp-map__airport" cx="12" cy="8" r="4" /> },
      ...['1 or 2 flights', '3 or 4', '5 to 7', '8 or more'].map((label, i) => ({ label, swatch: <path className="wp-map__arc" data-weight={i + 1} d="M1 8H23" /> })),
    ]}>
      {[20, 40, 60, 80].map((v) => (
        <g key={v}>
          <line className="wp-map__grat" x1="0%" x2="100%" y1={pc(v)} y2={pc(v)} />
          <line className="wp-map__grat" x1={pc(v)} x2={pc(v)} y1="0%" y2="100%" />
        </g>
      ))}
      {view.routes.map((route) => {
        const [a, b] = [where.get(route.a), where.get(route.b)];
        if (!a || !b || route.local) return null;
        const mid = { x: (a.x + b.x) / 2, y: (a.y + b.y) / 2 - Math.abs(a.x - b.x) / 8 };
        return (
          <svg className="wp-chart__lines" x="0" y="0" width="100%" height="100%" viewBox="0 0 100 100" preserveAspectRatio="none" key={`${route.a} ${route.b}`}>
            <path className="wp-map__arc" data-weight={route.weight} d={`M${a.x} ${a.y} Q${mid.x} ${mid.y} ${b.x} ${b.y}`} vectorEffect="non-scaling-stroke" />
          </svg>
        );
      })}
      {view.places.map((p, i) => (
        <g key={p.code}>
          <circle className="wp-map__airport" data-home={p.code === view.home ? '' : undefined} cx={pc(at[i].x)} cy={pc(at[i].y)} r={p.code === view.home ? 5 : 3} />
          <text className="wp-map__code" x={pc(at[i].x)} y={pc(at[i].y - 3)} textAnchor="middle">{`${p.code} ${p.flights}`}</text>
        </g>
      ))}
    </Figure>
  );
}

const FILLS = ['solid', 'lines', 'dots', 'cross'] as const;

/** Four fills that differ by pattern. The ids are the chart's own: several charts stand on a page. */
function usePatterns() {
  const id = useId().replace(/\W/g, '');
  const fill = (i: number) => (i % 4 === 0 ? undefined : `url(#${id}-${FILLS[i % 4]})`);
  const defs = (
    <defs>
      <pattern id={`${id}-lines`} data-series="2" width="6" height="6" patternUnits="userSpaceOnUse"><rect className="wp-chart__pat-bg" width="6" height="6" /><line className="wp-chart__pat-ink" x1="0" y1="6" x2="6" y2="0" /></pattern>
      <pattern id={`${id}-dots`} data-series="3" width="6" height="6" patternUnits="userSpaceOnUse"><rect className="wp-chart__pat-bg" width="6" height="6" /><circle className="wp-chart__pat-dot" cx="3" cy="3" r="1.5" /></pattern>
      <pattern id={`${id}-cross`} data-series="4" width="6" height="6" patternUnits="userSpaceOnUse"><rect className="wp-chart__pat-bg" width="6" height="6" /><path className="wp-chart__pat-ink" d="M0 0 L6 6 M6 0 L0 6" /></pattern>
    </defs>
  );
  return { fill, defs };
}

/** Bars per slot, stacked or side by side, with an optional line over them. */
export function Bars({ label, slots, series, stacked, line, latest, caption }: {
  label: string; slots: string[]; series: { name: string; values: (number | null)[] }[]; stacked?: boolean;
  line?: { name: string; values: (number | null)[] }; latest?: { at: number; name: string }; caption?: string;
}) {
  const { fill, defs } = usePatterns();
  const totals = slots.map((_, i) => series.reduce((sum, s) => sum + (s.values[i] ?? 0), 0));
  const highest = stacked ? totals : series.flatMap((s) => s.values.map((v) => v ?? 0));
  const top = Math.max(1, ...highest);
  const step = top > 200 ? 100 : top > 40 ? 20 : top > 8 ? 5 : 1;
  const scale = axis(highest, step, 0, step);
  const wide = (90 / slots.length) * 0.7 / (stacked ? 1 : series.length);
  const quiet = latest !== undefined && latest.at >= 0;
  return (
    <Figure label={label} caption={caption} keys={[
      ...series.map((s, n) => ({ label: s.name, swatch: barKey('wp-chart__bar', n, fill(n), quiet ? 'quiet' : undefined) })),
      ...(quiet ? [{ label: latest.name, swatch: barKey('wp-chart__bar', 0) }] : []),
      ...(line ? [{ label: line.name, swatch: lineKey() }] : []),
    ]}>
      {defs}
      <Grid scale={scale} />
      {slots.map((slot, i) => {
        let base = 0;
        return (
          <g key={i}>
            {series.map((s, n) => {
              const value = s.values[i];
              if (!value) return null;
              const from = stacked ? base : 0;
              base += value;
              const x = xAt(i, slots.length) - (stacked ? wide / 2 : (wide * series.length) / 2 - wide * n);
              return <rect className="wp-chart__bar" data-series={n + 1} data-kind={quiet && i !== latest.at ? 'quiet' : undefined} key={n} fill={fill(n)}
                x={pc(x)} width={pc(wide)} y={pc(yAt(from + value, scale))} height={pc(yAt(from, scale) - yAt(from + value, scale))} />;
            })}
            {(slots.length <= 12 || i === 0 || i === slots.length - 1) && <text className="wp-chart__tick wp-chart__tick--words" x={pc(xAt(i, slots.length))} y="94%" textAnchor="middle">{slot}</text>}
          </g>
        );
      })}
      {line && <Line points={line.values.map((v, i) => (v === null ? null : { x: xAt(i, slots.length), y: yAt(v, scale) }))} kind="median" />}
    </Figure>
  );
}

/** One evening from Dispatch to pushback, each piece by its pattern. A narrow piece drops its number. */
export function Timeline({ pieces, minutes, marks, names, label }: {
  pieces: { kind: string; from: number; to: number }[]; minutes: number; marks: number[]; names: Record<string, string>; label: string;
}) {
  const { fill, defs } = usePatterns();
  const kinds = ['waypoint', 'tool', 'pilot', 'unknown'];
  const x = (minute: number) => 4 + (minute / minutes) * 92;
  return (
    <Figure label={label} keys={[
      ...kinds.filter((kind) => pieces.some((p) => p.kind === kind)).map((kind) => ({ label: names[kind], swatch: barKey('wp-chart__seg', kinds.indexOf(kind), fill(kinds.indexOf(kind))) })),
      ...(marks.length ? [{ label: 'A newer plan read', swatch: <path className="wp-chart__best" d="M12 3 L17 13 L7 13 Z" /> }] : []),
    ]}>
      {defs}
      {pieces.map((piece, i) => (
        <g key={i}>
          <rect className="wp-chart__seg" data-series={kinds.indexOf(piece.kind) + 1} x={pc(x(piece.from))} width={pc(x(piece.to) - x(piece.from))} y="30%" height="35%" fill={fill(kinds.indexOf(piece.kind))} />
          {x(piece.to) - x(piece.from) > 9 && <text className="wp-chart__note" x={pc((x(piece.from) + x(piece.to)) / 2)} y="80%" textAnchor="middle">{`${Math.round(piece.to - piece.from)} min`}</text>}
        </g>
      ))}
      {marks.map((minute) => <text className="wp-chart__best" x={pc(x(minute))} y="22%" textAnchor="middle" key={minute}>▲</text>)}
    </Figure>
  );
}
