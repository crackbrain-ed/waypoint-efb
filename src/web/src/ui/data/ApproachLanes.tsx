import { Fragment } from 'react';
import { across, flapSegments, gateNm, gearAt, pathOf, speedOf, usualOf, type ApproachPoint, type LanePoint, type Segment, type UsualPoint } from '../lib/approach.ts';
import { freeRoom, NARROW, outward, runs, wordWidth, yAt, type Box } from '../lib/chart.ts';
import { Band, Beyond, Chart, Dot, FootWords, Line, Mark, sideOf, SideWords, type Signs, type Table } from './Chart.tsx';

export interface LaneApproach { id: string; touchdownSpeedKt: number | null; points: readonly ApproachPoint[] }
/** What stands around the lines of a lane. */
export interface LaneLook {
  /** Over the lane: "Height against a 3 degree path". */
  name: string;
  /** What it is measured against, in its row under the name. */
  note?: string;
  /** What the lane shows, in feet off the path or knots over the touchdown speed. A line beyond it runs out of the lane and is not bent to its edge: a sign stands there, and under the drawing its farthest value. */
  scale: { from: number; to: number };
  side: readonly { at: number; text: string }[];
  /** Settled is inside of it. */
  zone: { from: number; to: number };
  /** A word at the newest line: "about 60 ft above". */
  say?: { nm: number; text: string } | null;
  /** Why the newest approach has no line here, in a sentence. Said only when it has none. */
  why: string;
}
export interface ApproachLanesProps {
  /** The chart in one sentence, with what holds for the approaches before too. */
  label: string;
  /** The newest first, as they are read. */
  approaches: readonly LaneApproach[];
  /** In place of what is before the newest: where many more were, already worked out. Null in a lane: too few. */
  band?: { height: readonly UsualPoint[] | null; speed: readonly UsualPoint[] | null } | null;
  height: LaneLook;
  speed: LaneLook;
  /** "1,000 ft", and what is left of it in a narrow drawing: "1,000". */
  gates: readonly { feet: number; text: string; short: string }[];
  /** The two ends of the axis: "10 nm", "runway". Between them stand the figures alone. */
  ends: readonly [string, string];
  config: {
    /** The table's two columns, and on a phone the word beside the strip. */
    flaps: string;
    gear: string;
    step: (position: number) => { text: string; short: string };
    /** At the place where the gear came down. */
    gearDown: string;
    /** Where the landing flaps are set as a rule, in nautical miles. */
    usual?: { nm: number; text: string } | null;
    /** Why the flaps or the gear of the newest are not drawn, a sentence for each. */
    why?: readonly string[];
  };
  /** The table of the newest approach: over its first column, how each value is written, and what stands where there is none. */
  head: string;
  say: { nm: (nm: number) => string; height: (feet: number) => string; speed: (knots: number) => string; down: string; up: string; none: string; /** Before the farthest values that lie beyond a lane: "Beyond the drawing, at the farthest:". */ beyond: string; /** One of them: "last night +462 ft at 10.00 NM". */ far: (who: string, value: string, at: string) => string };
  signs: { newest: string; before: string; /** From ten approaches before the newest on, in place of `before`: "your usual, 19 approaches", and in the words of what lies beyond a lane. */ band?: { key: string; far: string }; zone: string; gate: string; gear: string; usual: string };
  /** Shown before the first approach. */
  empty: string;
}

/** What is drawn, all of it plain. */
interface Data {
  lanes: (Omit<LaneLook, 'why'> & { /** Which approaches they are, the newest first and then those before it. */ ids: string[]; before: LanePoint[][]; /** Of many approaches before, in place of their lines. */ usual: readonly UsualPoint[] | null; newest: LanePoint[] })[];
  gates: ApproachLanesProps['gates'];
  ends: readonly [string, string];
  strip: { side: string; segments: (Segment & { text: string; short: string })[]; gear: { nm: number; text: string } | null; usual: { nm: number; text: string } | null } | null;
  table: Table;
  /** What lies beyond the lanes, in words. */
  beyond: string | null;
  narrow?: boolean;
}

/** Over the plot of a lane its name and the gates, under it the distances; then the strip. */
const HEAD = 42, FOOT = 30, GAP = 14, STRIP = 80;
const plotOf = (narrow: boolean) => (narrow ? 124 : 150);
const topOf = (lane: number, narrow: boolean) => lane * (HEAD + plotOf(narrow) + FOOT + GAP);
const highOf = ({ lanes, strip }: Pick<Data, 'lanes' | 'strip'>, narrow: boolean) => topOf(lanes.length, narrow) + (strip ? STRIP : -GAP);

const edges = ({ lanes, strip, narrow }: Data) => ({ left: sideOf([...lanes.flatMap((l) => l.side.map((s) => s.text)), ...(narrow && strip ? [strip.side] : [])]), right: 6, top: 0, bottom: 0 });
const tableOf = (data: Data) => data.table;
const briefly = (data: Data): Data => ({ ...data, narrow: true, gates: data.gates.map((g) => ({ ...g, text: g.short })), strip: data.strip && { ...data.strip, segments: data.strip.segments.map((s) => ({ ...s, text: s.short })) } });

/** The scale of a lane holds both ends of its zone. */
const scaleOf = ({ scale, zone }: Pick<LaneLook, 'scale' | 'zone'>) => ({ from: Math.min(scale.from, zone.from), to: Math.max(scale.to, zone.to) });
/** Where a line is farthest beyond its lane, under it and over it. */
function farOf(points: readonly LanePoint[], { from, to }: { from: number; to: number }): { way: -1 | 1; nm: number; value: number }[] {
  const known = points.flatMap((p) => (p.value === null ? [] : [{ nm: p.nm, value: p.value }])), over = known.filter((p) => p.value > to), under = known.filter((p) => p.value < from);
  return [...(over.length ? [{ way: 1 as const, ...over.reduce((a, b) => (b.value > a.value ? b : a)) }] : []), ...(under.length ? [{ way: -1 as const, ...under.reduce((a, b) => (b.value < a.value ? b : a)) }] : [])];
}

/** Where a line meets the edge of its lane, under it and over it: each time it leaves and each time it comes back. A stretch beyond that has no way back in is told where it is farthest. */
function leaves(points: readonly LanePoint[], { from, to }: { from: number; to: number }): { way: -1 | 1; nm: number }[] {
  return ([1, -1] as const).flatMap((way) => {
    const edge = way > 0 ? to : from, off = (p?: LanePoint) => (p === undefined || p.value === null ? null : (p.value - edge) * way), found: { way: -1 | 1; nm: number }[] = [];
    for (let i = 0; i < points.length; i++) {
      if (!((off(points[i]) ?? 0) > 0)) continue;
      const first = i;
      while ((off(points[i + 1]) ?? 0) > 0) i++;
      const met = [[first, first - 1], [i, i + 1]].flatMap(([out, back]) => { const far = off(points[out])!, near = off(points[back]); return near === null ? [] : [points[out].nm + (far / (far - near)) * (points[back].nm - points[out].nm)]; });
      const farthest = points.slice(first, i + 1).reduce((a, b) => (off(b)! > off(a)! ? b : a)).nm;
      found.push(...(met.length ? met : [farthest]).map((nm) => ({ way, nm })));
    }
    return found;
  });
}
/** One end of the usual as a line. */
const endOf = (usual: readonly UsualPoint[], end: 'from' | 'to'): LanePoint[] => usual.map((p) => ({ nm: p.nm, value: p.usual && p.usual[end] }));
/** Half of a sign at the edge. Places closer together than a whole one have one sign between them. */
const SIGN = 6;
function joined(places: readonly number[]): number[] {
  const groups: number[][] = [];
  for (const x of [...places].sort((a, b) => a - b)) if (groups.length && x - groups.at(-1)!.at(-1)! < 2 * SIGN) groups.at(-1)!.push(x); else groups.push([x]);
  return groups.map((g) => (g[0] + g.at(-1)!) / 2);
}

/** The value of a line at a distance, between the two points beside it. */
function valueAt(points: readonly LanePoint[], nm: number): number | null {
  const after = points.findIndex((p) => p.nm <= nm), b = points[after], a = points[after - 1];
  if (!b || b.nm === nm || !a) return b?.value ?? null;
  return a.value === null || b.value === null ? null : a.value + ((a.nm - nm) / (a.nm - b.nm)) * (b.value - a.value);
}

function draw({ lanes, gates, ends, strip, narrow = false }: Data, box: Box) {
  const x = (nm: number) => box.left + (across(nm) / 100) * (box.right - box.left), plot = plotOf(narrow);
  /** The middle of a strong word at this place, never over the edge of the plot. */
  const inside = (at: number, text: string) => { const half = wordWidth(text, true) / 2; return Math.max(box.left + half, Math.min(box.width - half, at)); };
  const nmOf = (at: number) => 10 - ((at - box.left) / (box.right - box.left)) * 10;
  /** A word over the newest line, clear of it from its first letter to its last; under it where there is no room above. */
  const beside = ({ newest, scale }: Data['lanes'][number], { nm, text }: { nm: number; text: string }, at: Box) => {
    if (valueAt(newest, nm) === null) return null;
    const middle = inside(x(nm), text), half = wordWidth(text, true) / 2, on = [nmOf(middle - half), ...newest.map((p) => p.nm).filter((p) => Math.abs(x(p) - middle) < half), nmOf(middle + half)]
      .flatMap((p) => { const v = valueAt(newest, p); return v === null ? [] : [Math.max(at.top, Math.min(at.bottom, yAt(v, scale, at)))]; });
    const above = Math.min(...on) - 10;
    return <text className="wl-approach-lanes__say" x={middle} y={above > at.top + 12 ? above : Math.max(...on) + 20} textAnchor="middle">{text}</text>;
  };
  const drawn = lanes.map((given, i) => {
    const lane = { ...given, scale: scaleOf(given) };
    /** At the edge at each place where a line leaves the lane, with its tip outside. */
    const signs = (points: readonly LanePoint[], newest = false, only?: -1 | 1) => {
      const met = leaves(points, lane.scale);
      return (only ? [only] : [1, -1]).flatMap((way) => joined(met.filter((m) => m.way === way).map((m) => x(m.nm))).map((place) => <path className="wl-chart__dot" data-sign={newest ? 'in' : 'before'} data-newest={newest || undefined} data-beyond="" d={outward(place, way > 0 ? at.top + 4 : at.bottom - 4, { x: 0, y: -way }, SIGN)} key={`${way} ${place}`} />));
    };
    const top = topOf(i, narrow) + HEAD, at: Box = { ...box, top, bottom: top + plot }, own = { top: 0, bottom: plot };
    /** The usual between its two ends, in one piece as far as it goes without a gap. */
    const area = (usual: readonly UsualPoint[]) => runs(usual.map((p) => (p.usual ? { x: x(p.nm) - box.left, top: yAt(p.usual.to, lane.scale, own), bottom: yAt(p.usual.from, lane.scale, own) } : null)))
      .map((run) => `M${[...run.map((p) => [p.x, p.top]), ...[...run].reverse().map((p) => [p.x, p.bottom])].map(([a, b]) => `${+a.toFixed(1)} ${+b.toFixed(1)}`).join('L')}Z`).join('');
    const line = (points: readonly LanePoint[]) => points.map((p) => (p.value === null ? null : { x: x(p.nm) - box.left, y: yAt(p.value, lane.scale, own) }));
    return (
      <g key={lane.name}>
        <text className="wl-approach-lanes__name" x="0" y={top - HEAD + 16}>{lane.name}</text>
        {lane.note && <text className="wl-chart__word" x="0" y={top - 7}>{lane.note}</text>}
        <Band box={at} scale={lane.scale} from={lane.zone.from} to={lane.zone.to} />
        {/* On whole pixels: between two of them so thin a line has half its colour. */}
        {gates.map((g) => <path className="wl-approach-lanes__gate" shapeRendering="crispEdges" d={`M${x(gateNm(g.feet))} ${top}V${top + plot}`} key={g.feet} />)}
        {i === 0 && gates.map((g) => <text className="wl-chart__word" x={x(gateNm(g.feet))} y={top - 7} textAnchor="middle" key={g.feet}>{g.text}</text>)}
        <SideWords box={at} scale={lane.scale} words={lane.side} />
        {/* A drawing of its own: what runs out of the lane ends at its edge. */}
        <svg x={box.left} y={top} width={box.right - box.left} height={plot}>
          {lane.usual && <path className="wl-approach-lanes__usual" d={area(lane.usual)} />}
          <g className="wl-approach-lanes__past">{lane.before.map((points, n) => <Line points={line(points)} straight quiet key={lane.ids[n + 1]} />)}</g>
          <Line points={line(lane.newest)} straight newest key={lane.ids[0]} />
        </svg>
        {lane.before.map((points, n) => <Fragment key={lane.ids[n + 1]}>{signs(points)}</Fragment>)}
        {lane.usual && (['to', 'from'] as const).map((end) => <Fragment key={end}>{signs(endOf(lane.usual!, end), false, end === 'to' ? 1 : -1)}</Fragment>)}
        {signs(lane.newest, true)}
        {lane.say && beside(lane, lane.say, at)}
        <FootWords box={{ ...box, height: top + plot + FOOT }} words={[{ x: x(10) + wordWidth(ends[0]) / 2, text: ends[0] }, { x: x(0) - wordWidth(ends[1]) / 2, text: ends[1] }, ...[8, 6, 4, 2].map((nm) => ({ x: x(nm), text: `${nm}` }))]} />
      </g>
    );
  });
  if (!strip) return drawn;

  // Two rows for words, the strip, and the names of its steps.
  const top = topOf(lanes.length, narrow), y = top + 50, free = freeRoom(box.width), { segments, gear, usual } = strip;
  const words = [gear, usual].flatMap((one) => {
    if (!one) return [];
    const at = { x: inside(x(one.nm), one.text), anchor: 'middle', strong: true }, row = [y - 14, y - 32].find((row) => free({ ...at, y: row }, one.text));
    return row === undefined ? [] : [<text className="wl-chart__word wl-chart__word--strong" x={at.x} y={row} textAnchor="middle" key={one.text}>{one.text}</text>];
  });
  return (
    <>
      {drawn}
      {narrow && <text className="wl-chart__word" x={box.left - 8} y={y + 5} textAnchor="end">{strip.side}</text>}
      {segments.map((s) => {
        const from = x(10) + (s.x / 100) * (box.right - box.left), width = (s.width / 100) * (box.right - box.left), name = [s.text, s.short].find((text) => width > wordWidth(text));
        return (
          <g key={s.x}>
            <path className="wl-approach-lanes__config" d={`M${from + 1.5} ${y}H${from + Math.max(2, width - 1.5)}`} />
            {name && <text className="wl-approach-lanes__step" x={from + width / 2} y={y + 22} textAnchor="middle">{name}</text>}
          </g>
        );
      })}
      {usual && <Mark x={x(usual.nm)} y={y} />}
      {gear && <Dot x={x(gear.nm)} y={y} kind="in" newest size={5} />}
      {words}
    </>
  );
}

const under = ({ beyond }: Data) => beyond && <Beyond text={beyond} />;
const told = (points: readonly LanePoint[]) => points.filter((p) => p.value !== null).length > 1;

/** The last approaches over each other, the newest bright: height and speed on one axis, and under them its flaps and gear. From ten before the newest on they are one band, the usual; fewer are drawn each by itself. A lane that nothing was recorded for is not drawn, and its reason stands under the chart. */
export function ApproachLanes({ label, approaches, band, height, speed, gates, ends, config, head, say, signs, empty }: ApproachLanesProps) {
  const newest = approaches.at(0), points = newest?.points ?? [];
  const all = ([[height, pathOf, band?.height], [speed, speedOf, band?.speed]] as const).map(([{ why, ...look }, of, wide]) => ({ wide, why, look, newest: newest ? of(newest) : [], past: approaches.slice(1).map((a) => ({ id: a.id, points: of(a) })).filter((a) => told(a.points)) })).map((l) => { const before = l.past.map((a) => a.points); return { ...l, before, usual: l.wide ?? usualOf(before) }; });
  const lanes = all.filter((l) => told(l.newest) || l.before.length > 0 || l.usual).map(({ look, newest: line, past, before, usual }) => ({ ...look, ids: [newest!.id, ...past.map((a) => a.id)], newest: told(line) ? line : [], before: usual ? [] : before, usual }));
  const segments = flapSegments(points).map((s) => ({ ...s, ...config.step(s.position) })), at = gearAt({ points }), gear = at === null ? null : { nm: at, text: config.gearDown };
  const usual = config.usual || null, strip = segments.length || gear || usual ? { side: config.flaps, segments, gear, usual } : null;
  const whys = newest ? [...all.filter((l) => !told(l.newest)).map((l) => ({ about: l.look.name, text: l.why })), ...(config.why ?? []).map((text) => ({ about: '', text }))] : [];

  const own = newest?.touchdownSpeedKt ?? null, [, over] = all, by = new Map(over.newest.map((p) => [p.nm, p.value])), cell = (value: number | null | undefined, write: (n: number) => string) => (value === null || value === undefined ? say.none : write(value));
  // What a word in the drawing says of the newest is a row too, after its points.
  const words = [...[height, speed].map(({ name }) => { const l = lanes.find((lane) => lane.name === name); return l?.say && valueAt(l.newest, l.say.nm) !== null ? l.say : null; }), usual].flatMap((w, column) => (w ? [{ id: `${column}, ${w.text}`, cells: [say.nm(w.nm), ...[0, 1, 2, 3].map((c) => (c === column ? w.text : ''))] }] : []));
  const table: Table = {
    head: [head, height.name, speed.name, config.flaps, config.gear],
    rows: [...pathOf({ points }).map((p, i) => ({ id: `${p.nm}`, cells: [say.nm(p.nm), cell(p.value, say.height), cell(own === null ? null : by.get(p.nm), say.speed), cell(points[i].flaps, (n) => config.step(n).text), points[i].gearDown === null ? say.none : points[i].gearDown ? say.down : say.up] })), ...words],
  };
  const beyond = lanes.flatMap((lane) => ([[signs.newest, [lane.newest]], [signs.before, lane.before], [signs.band?.far ?? signs.before, lane.usual ? [endOf(lane.usual, 'to'), endOf(lane.usual, 'from')] : []]] as const).flatMap(([who, lines]) => [1, -1].flatMap((way) => {
    const far = lines.flatMap((line) => farOf(line, scaleOf(lane))).filter((f) => f.way === way).sort((a, b) => (b.value - a.value) * way)[0];
    return far ? [`${lane.name}, ${say.far(who, (lane.name === height.name ? say.height : say.speed)(far.value), say.nm(far.nm))}`] : [];
  })));
  const key: Signs = [
    ...(lanes.some((l) => l.newest.length) ? [{ kind: { drawn: <Line points={[{ x: 1, y: 8 }, { x: 23, y: 8 }]} newest /> }, text: signs.newest }] : []),
    ...(lanes.some((l) => l.before.length) ? [{ kind: 'quiet' as const, text: signs.before }] : []),
    ...(lanes.some((l) => l.usual) ? [{ kind: { drawn: <path className="wl-approach-lanes__usual" d="M1.5 2.5H22.5V13.5H1.5Z" /> }, text: signs.band?.key ?? signs.before }] : []),
    ...(lanes.length ? [{ kind: 'band' as const, text: signs.zone }, { kind: { drawn: <path className="wl-approach-lanes__gate" shapeRendering="crispEdges" d="M12 0V16" />, air: 10 }, text: signs.gate }] : []),
    ...(gear ? [{ kind: { drawn: <Dot x={12} y={8} kind="in" newest size={5} />, air: 6 }, text: signs.gear }] : []), ...(usual ? [{ kind: { drawn: <Mark x={12} y={8} />, air: 4 }, text: signs.usual }] : []),
  ];
  return (
    <div>
      {(!newest || lanes.length > 0 || strip) && <Chart label={label} data={{ lanes, gates, ends, strip, table, beyond: beyond.length ? `${say.beyond} ${beyond.join('; ')}.` : null }} draw={draw} table={tableOf} short={briefly} edges={edges} under={under} height={(width) => highOf({ lanes, strip }, width < NARROW)} empty={newest ? undefined : empty} signs={key} />}
      {whys.length > 0 && <ul className="wl-approach-lanes__why">{whys.map((w) => <li key={w.about + w.text}>{w.about && <b>{w.about}. </b>}{w.text}</li>)}</ul>}
    </div>
  );
}
