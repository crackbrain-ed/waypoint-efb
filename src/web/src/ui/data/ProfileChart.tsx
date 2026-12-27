import { useEffect, useMemo, useRef } from 'react';
import { Drawing } from '../base/Icon.tsx';
import { usual, wordWidth } from '../lib/chart.ts';
import { placeLabels, type Label } from '../lib/labels.ts';
import { alongAt, wayOf } from '../lib/pick.ts';
import { GROUND, lines, timeAt, xOf, yOf, type Scale } from '../lib/profile.ts';
import { useSame } from '../lib/same.ts';
import { useWidth } from '../lib/width.ts';

/** A height at a place along the flight: a time, or a distance. Null where it is not known. */
export interface HeightAt { at: number; height: number | null }
export interface ProfileMark {
  id: string;
  /** Where it was planned, and where it was; one of them may be missing. */
  plan?: number;
  flown?: number;
  /** Where it is expected now, when it is still ahead and not where it was planned: a small dot, and its label stands there. */
  estimate?: number;
  /** The height it is drawn at: planned, and flown. */
  planHeight?: number;
  height?: number;
  /** "Top of climb 10:19Z", and under it "2 min late". */
  text: string;
  words?: string;
  /** Which side of its point the label prefers. */
  side: 'start' | 'end';
}
export interface ProfileChartProps {
  /** The chart in one sentence. */
  label: string;
  /** The way from left to right, in the measure of the lines. */
  scale: Scale;
  flown: readonly HeightAt[];
  plan?: readonly HeightAt[];
  /** The real flight of the same route. */
  real?: readonly HeightAt[];
  gaps?: readonly { from: number; to: number; words: string }[];
  marks?: readonly ProfileMark[];
  stages?: readonly { id: string; icon: string; name: string; at: number }[];
  /** Lines across, with their names. */
  levels?: readonly { height: number; name: string }[];
  /** Words along the ground: the hours. */
  ticks?: readonly { at: number; text: string }[];
  /** Under the chart: where it begins, what the lines are, where it ends. */
  from: string;
  to: string;
  lineWords: string;
  /** The names of the two places, under where it begins and ends. Null: nobody knows it. */
  names?: { from: string | null; to: string | null };
  /** The city drawings at its two ends, by the drawing's name as "sofia". Only decoration; null: there is none. */
  cities?: { from: string | null; to: string | null };
  /** Instead of the lines, where there is nothing to draw. */
  empty?: string;
  /** The reading under the finger, the mouse or the keys: the page reads it from the recording. `step`: how far an arrow goes; `none`: what is said of the chart before anything is read. */
  reading?: { none: string; value: { at: number; height: number | null; name: string; text: string } | null; onRead: (at: number | null) => void; step: number; press: string };
}

/** Before it is measured it is drawn as on a tablet. */
const USUAL = 700;
/** The size of a city drawing, and the width of a chart from which it is drawn whole. */
const CITY = { width: 400, height: 120, from: 900 };

/** Which of the stages have room for their names; the signs alone need less. */
function roomFor(stages: readonly { name: string; at: number }[], x: (at: number) => number, width: number): ('name' | 'sign' | null)[] {
  const signs: number[] = [], fits: ('name' | 'sign' | null)[] = stages.map((s) => {
    const at = (x(s.at) / 100) * width, free = signs.every((other) => Math.abs(at - other) >= 22);
    if (free) signs.push(at);
    return free ? 'sign' : null;
  });
  const taken: [number, number][] = [];
  stages.forEach((s, i) => {
    if (!fits[i]) return;
    const at = (x(s.at) / 100) * width, half = (wordWidth(s.name) + 24) / 2, from = at - half, to = at + half;
    if (from < 0 || to > width || signs.some((other) => other !== at && other + 11 > from && other - 11 < to) || taken.some(([a, b]) => a < to + 6 && b > from - 6)) return;
    taken.push([from, to]);
    fits[i] = 'name';
  });
  return fits;
}

/** Everything that is drawn, as plain data: the same values again draw nothing. */
type Drawn = Required<Pick<ProfileChartProps, 'scale' | 'flown' | 'plan' | 'real' | 'gaps' | 'marks' | 'stages' | 'levels' | 'ticks'>> & Pick<ProfileChartProps, 'cities' | 'empty'>;
/** A line across without so much room under the next higher one stands there without its name. */
const WORD = 18;
const px = (n: number) => +n.toFixed(1);
const upTo = (high: number) => (percent: number) => px((percent / 100) * high);
const along = (scale: Scale, width: number) => (at: number) => px((xOf(at, scale) / 100) * width);

/** Each mark with its place, and with its label: beside it, or under the chart where it has no room, so a phone has every one too. */
function placed({ marks, scale }: Drawn, width: number, up: (percent: number) => number) {
  const drawn = marks.flatMap((m) => { const at = m.flown ?? m.estimate ?? m.plan; return at === undefined ? [] : [{ ...m, at, y: up(yOf((m.flown !== undefined ? m.height : m.planHeight) ?? 0)) }]; });
  const labels = placeLabels(drawn.map((m): Label => ({ key: m.id, x: xOf(m.at, scale), anchor: m.side, text: m.text, words: m.words ?? '' })), width, wordWidth('m'));
  return drawn.map((m) => ({ ...m, spot: labels[m.id]! }));
}

/** The two cities at the ends of a way, standing on its ground, each so wide. */
export function Cities({ cities, left, right, floor, width }: { cities?: ProfileChartProps['cities']; left: number; right: number; floor: number; width: number }) {
  const height = (width * CITY.height) / CITY.width;
  return cities && ([['from', cities.from, left], ['to', cities.to, right - width]] as const).map(([end, name, x]) => name && (
    <svg className="wl-profile-chart__city" x={x} y={floor} overflow="visible" key={end}><use href={`#sky-${name}`} xlinkHref={`#sky-${name}`} y={-height} width={width} height={height} /></svg>
  ));
}

/** The drawing, in pixels: a function of its data and its width alone. The reading lies over it and draws nothing of it again. */
function draw(data: Drawn, marks: ReturnType<typeof placed>, width: number, high: number) {
  const { scale, flown, plan, real, gaps, stages, levels, ticks, cities, empty } = data, x = along(scale, width), up = upTo(high), floor = up(GROUND), known = flown.filter((p) => p.height !== null);
  const heightBefore = (at: number) => known.filter((p) => p.at <= at).at(-1)?.height ?? 0;
  const fits = roomFor(stages, (at) => xOf(at, scale), width);
  const words = (t: { at: number; text: string }) => { const at = x(t.at), half = (wordWidth(t.text)) / 2 + 6; return [at - half, at + half]; };
  const hours = ticks.reduce<{ at: number; text: string }[]>((all, t) => (words(t)[0] > 0 && words(t)[1] < width && (!all.length || words(all.at(-1)!)[1] < words(t)[0]) ? [...all, t] : all), []);
  return (
    <>
      <Cities cities={cities} left={0} right={width} floor={floor} width={CITY.width * Math.min(1, width / CITY.from)} />
      {levels.map((l, i) => (
        <g key={l.name}>
          <line className="wl-chart__grid" x1="0" x2={width} y1={up(yOf(l.height))} y2={up(yOf(l.height))} />
          {levels.slice(i + 1).every((higher) => up(yOf(l.height)) - up(yOf(higher.height)) >= WORD) && <text className="wl-chart__word" x="0" y={up(yOf(l.height)) - 4}>{l.name}</text>}
        </g>
      ))}
      <svg width={width} height={high} viewBox="0 0 1000 100" preserveAspectRatio="none">
        {shownOf(gaps, scale).map((g) => {
          const [a, b] = [xOf(Math.max(g.from, scale.from), scale) * 10, xOf(Math.min(g.to, scale.to), scale) * 10], top = yOf(heightBefore(g.from));
          return <rect className="wl-profile-chart__gap" x={a} width={b - a} y={top} height={GROUND - top} key={g.from} />;
        })}
        {([['plan', plan], ['real', real]] as const).flatMap(([kind, points]) => lines(scale, points, []).map((l) => <path className={`wl-profile-chart__${kind}`} d={l.line} vectorEffect="non-scaling-stroke" key={kind + l.line} />))}
        {lines(scale, flown, gaps).map((l) => <path className="wl-profile-chart__flown" d={l.line} vectorEffect="non-scaling-stroke" key={l.line} />)}
      </svg>
      <line className="wl-profile-chart__ground" x1="0" x2={width} y1={floor} y2={floor} />
      {hours.map((t) => <text className="wl-chart__word" x={x(t.at)} y={floor - 6} textAnchor="middle" key={t.at}>{t.text}</text>)}
      {stages.map((s, i) => fits[i] && (
        <g className="wl-profile-chart__stage" transform={`translate(${px(x(s.at) - (fits[i] === 'name' ? (wordWidth(s.name) + 24) / 2 : 9))} ${floor + 8})`} key={s.id}>
          <svg className="wl-profile-chart__sign" width="18" height="18" viewBox="0 0 24 24"><Drawing prefix="wl-i-" name={s.icon} known={window.wlIcons} /></svg>
          {fits[i] === 'name' && <text className="wl-chart__word" x="24" y="14">{s.name}</text>}
        </g>
      ))}
      {marks.map(({ spot, ...m }) => {
        const low = spot.row === 2, side = px(x(m.at) + (spot.anchor === 'end' ? -0.005 : 0.005) * width);
        return (
          <g key={m.id}>
            {spot.free && <line className="wl-profile-chart__leader" x1={x(m.at)} x2={x(m.at)} y1={low ? 34 : 2} y2={m.y} />}
            {m.plan !== undefined && <circle className="wl-profile-chart__mark" data-state="plan" cx={x(m.plan)} cy={up(yOf(m.planHeight ?? 0))} r="4" />}
            {m.flown === undefined && m.estimate !== undefined && m.estimate !== m.plan && <circle className="wl-profile-chart__estimate" cx={x(m.estimate)} cy={m.y} r="2" />}
            {m.flown !== undefined && <circle className="wl-profile-chart__mark" cx={x(m.flown)} cy={m.y} r="4" />}
            {spot.free && <text className="wl-chart__word wl-chart__word--strong" x={side} y={low ? 44 : 12} textAnchor={spot.anchor}>{m.text}</text>}
            {spot.free && m.words && <text className="wl-chart__word" x={side} y={low ? 58 : 26} textAnchor={spot.anchor}>{m.words}</text>}
          </g>
        );
      })}
      {empty && !known.length && !plan.length && <text className="wl-chart__word" x={width / 2} y={up(55)} textAnchor="middle">{empty}</text>}
    </>
  );
}
const shownOf = (gaps: Drawn['gaps'], scale: Scale) => gaps.filter((g) => g.to > scale.from && g.from < scale.to);

/** The height that was flown, over the height that was planned, for one whole flight. */
export function ProfileChart(props: ProfileChartProps) {
  const { label, scale, flown, plan = [], real = [], gaps = [], marks = [], stages = [], levels = [], ticks = [], from, to, lineWords, names, cities, empty, reading } = props;
  const [place, measured] = useWidth<HTMLDivElement>(), width = measured || USUAL, high = usual(width), up = upTo(high), floor = up(GROUND), pinned = useRef(false);
  const data = useSame<Drawn>({ scale, flown, plan, real, gaps, marks, stages, levels, ticks, cities, empty });
  const spots = useMemo(() => placed(data, width, upTo(high)), [data, width, high]), drawing = useMemo(() => draw(data, spots, width, high), [data, spots, width, high]);
  const x = along(scale, width), last = flown.filter((p) => p.height !== null).at(-1), lost = shownOf(gaps, scale), tight = spots.filter((m) => !m.spot.free);
  const readable = !!reading && flown.length > 0, first = flown[0], end = flown.at(-1);
  const read = (at: number | null) => { if (readable && at !== null && !Number.isNaN(at)) reading.onRead(Math.min(end!.at, Math.max(first.at, at))); };
  const under = (at: number | null) => read(at === null ? null : timeAt(at, scale));
  const now = readable ? reading.value : null;
  const over = spots.filter((m) => m.spot.free).map((m) => [m.text, m.words].filter(Boolean).join(', '));
  // The page has taken the reading away, by Escape too: the mouse reads again.
  useEffect(() => { if (!now) pinned.current = false; }, [now]);
  const picture = (
    <svg className="wl-chart" style={{ height: high }} aria-hidden="true">
      {drawing}
      {last && !now && <circle className="wl-profile-chart__mark" cx={x(Math.min(last.at, scale.to))} cy={up(yOf(last.height!))} r="4" />}
      {now && <line className="wl-profile-chart__read" x1={x(now.at)} x2={x(now.at)} y1="0" y2={floor} />}
      {now?.height != null && <circle className="wl-profile-chart__mark" cx={x(now.at)} cy={up(yOf(now.height))} r="6" />}
    </svg>
  );
  return (
    <div>
      {readable ? (
        <div className="wl-profile-chart" ref={place} role="slider" tabIndex={0} aria-label={label} aria-valuemin={first.at} aria-valuemax={end!.at} aria-valuenow={now?.at ?? first.at} aria-valuetext={now?.name ?? reading.none}
          data-press={reading.press}
          onPointerMove={(e) => { if (e.pointerType !== 'mouse' || !pinned.current) under(alongAt(e)); }}
          onPointerLeave={() => { if (!pinned.current) reading.onRead(null); }}
          onClick={(e) => { pinned.current = true; under(alongAt(e)); }}
          onKeyDown={(e) => {
            const way = wayOf(e);
            if (way === null) return;
            pinned.current = true;
            read(Number.isFinite(way) ? (now ? now.at + way * reading.step : first.at) : way < 0 ? first.at : end!.at);
          }}>{picture}</div>
      ) : <div className="wl-profile-chart" ref={place} role="img" aria-label={label}>{picture}</div>}
      <p className="wl-profile-chart__foot"><span>{from}</span><span className="wl-profile-chart__key">{lineWords}</span><span>{to}</span></p>
      {(names?.from || names?.to) && <p className="wl-profile-chart__names"><span>{names.from}</span><span>{names.to}</span></p>}
      {tight.length + lost.length > 0 && <ul className="wl-profile-chart__notes">{tight.map((m) => <li key={m.id}><b>{m.text}</b> {m.words}</li>)}{lost.map((g) => <li key={g.from}>{g.words}</li>)}</ul>}
      {reading && <p className="wl-profile-chart__said" role="status">{now && <><b>{now.name}</b> {now.text}</>}</p>}
      {over.length > 0 && <ul className="wl-said">{over.map((text) => <li key={text}>{text}</li>)}</ul>}
    </div>
  );
}
