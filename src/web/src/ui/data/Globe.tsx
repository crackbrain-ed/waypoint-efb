import { useEffect, useId, useMemo, useRef, useState, type KeyboardEvent, type PointerEvent } from 'react';
import { Icon } from '../base/Icon.tsx';
import { NARROW, type Box } from '../lib/chart.ts';
import { between, discOf, isPlaced, landOf, namesOf, netOf, pressed, seenOf, startView, STEP, thickOf, TURN, wayOver, within, type Place, type View, type Way } from '../lib/globe.ts';
import { spotAt } from '../lib/pick.ts';
import { lineClock, onceAFrame } from '../line/lineClock.ts';
import { Chart, DRAG, type Signs } from './Chart.tsx';

/** What a point is, by its shape: an airport, a focus airport, an event of the airline, a tour, an event of the network. */
export type PlaceKind = 'airport' | 'focus' | 'event' | 'tour' | 'network';
export interface GlobePlace extends Place {
  name?: string;
  /** "12 visits", for the table. */
  figure: string;
}
export interface GlobeRoute extends Way {
  /** "7 flights", for the table. */
  figure: string;
}
/** A connection that nobody has flown yet, as between the airports of an event. */
export interface GlobeLine { a: string; b: string; dash?: boolean; /** Whose it is, for the table. */ figure: string }
interface Data {
  /** One without a position stands in the table and is not drawn. */
  places: readonly GlobePlace[];
  /** Both ways together. One with the same airport at both ends stands in the table and is not drawn. */
  routes?: readonly GlobeRoute[];
  lines?: readonly GlobeLine[];
  /** What an airport is, where it is more than one. */
  kinds?: readonly { code: string; kind: PlaceKind }[];
  /** The code of the chosen airport. */
  value: string;
  /** The two columns of the table, for who can't see the globe. */
  head: readonly [string, string];
}
export interface GlobeProps extends Data {
  /** The globe in one sentence. */
  label: string;
  /** Its keys in a sentence: the arrows, plus and minus. */
  keys: string;
  /** What is said of the chosen airport. */
  said: string;
  /** What the key says of each kind of point and of a dashed line. Only what is drawn is named. */
  signs?: Partial<Record<PlaceKind | 'dash', string>>;
  larger: string;
  smaller: string;
  /** Stands there in place of the globe where there is no airport. */
  empty?: string;
  press: { turn: string; larger: string; smaller: string };
  onChoose: (code: string) => void;
  /** Enter on the chosen airport, or a second press on it. */
  onOpen?: (code: string) => void;
  /** One more for each press on a row of the list: so an airport that is chosen already comes back to the middle too. */
  asked?: number;
}

/** Never the whole height of the window: a finger on the globe turns it, one beside it moves the page. */
const heightOf = (width: number) => Math.min(width < NARROW ? 350 : 470, Math.round(window.innerHeight * 0.7));
/** The corner of the two buttons: no name stands under them. */
const cornerOf = (width: number, height: number) => ({ left: width - 48, right: width, top: height - 100, bottom: height });

function table({ head, places, routes = [], lines = [] }: Data) {
  const ends = ({ a, b }: { a: string; b: string }) => (a === b ? a : `${a}, ${b}`);
  return { head, rows: [
    ...places.map((p) => ({ id: p.code, cells: [p.name ? `${p.code}, ${p.name}` : p.code, p.figure] })),
    ...routes.map((r, i) => ({ id: `route-${i}`, cells: [ends(r), r.figure] })), ...lines.map((l, i) => ({ id: `line-${i}`, cells: [ends(l), l.figure] })),
  ] };
}

/** One airport: its shape says what it is. */
function Mark({ x, y, kind, size, chosen }: { x: number; y: number; kind: PlaceKind; size: number; chosen?: boolean }) {
  const s = size + 1, shape = { className: 'wl-globe__place', 'data-kind': kind, 'data-chosen': chosen || undefined };
  if (kind === 'focus') return <path {...shape} d={`M${x} ${y - s - 1}L${x + s + 1} ${y}L${x} ${y + s + 1}L${x - s - 1} ${y}Z`} />;
  if (kind === 'tour') return <rect {...shape} x={x - s} y={y - s} width={2 * s} height={2 * s} />;
  return <circle {...shape} cx={x} cy={y} r={kind === 'airport' ? size : s} />;
}
const kindsOf = ({ kinds = [] }: Data) => new Map(kinds.map((k) => [k.code, k.kind]));
const signsOf = (words: GlobeProps['signs'] = {}) => (data: Data): Signs => {
  const kinds = kindsOf(data), placed = data.places.filter(isPlaced), used = new Set(placed.map((p) => kinds.get(p.code) ?? 'airport')), codes = new Set(placed.map((p) => p.code));
  return [
    ...(['airport', 'focus', 'event', 'tour', 'network'] as const).flatMap((kind) => { const text = words[kind]; return text && used.has(kind) ? [{ kind: { drawn: <Mark x={12} y={8} kind={kind} size={4} />, air: 6 }, text }] : []; }),
    ...(words.dash && data.lines?.some((l) => l.dash && codes.has(l.a) && codes.has(l.b)) ? [{ kind: { drawn: <path className="wl-globe__route" data-dash d="M1 8H23" /> }, text: words.dash }] : []),
  ];
};

/** The globe at one view: the sea, the land, a net of lines, the routes and the airports, each flat in one colour. */
function draw(data: Data, { width, height }: Box, view: View, id: string) {
  const { places, routes = [], lines = [], value } = data, disc = discOf(width, height, view), kinds = kindsOf(data);
  const at = new Map(places.filter(isPlaced).map((p) => [p.code, p])), seen = seenOf(places, view, width, height), most = Math.max(0, ...routes.map((r) => r.flights));
  const way = ({ a, b }: { a: string; b: string }) => { const from = at.get(a), to = at.get(b); return from && to ? wayOver(from, to, view, disc) : ''; };
  const names = namesOf(seen, value, width, height, cornerOf(width, height));
  return (
    <g className="wl-globe__sight" clipPath={`url(#${id})`}>
      {/* Turned large, it is cut at the corners of its room. */}
      <clipPath id={id}><rect width={width} height={height} rx="8" /></clipPath>
      <circle className="wl-globe__sea" cx={disc.x} cy={disc.y} r={disc.r} />
      <path className="wl-globe__net" d={netOf(view, disc)} />
      <path className="wl-globe__land" d={landOf(view, disc)} />
      {lines.map((l, i) => <path className="wl-globe__route" data-dash={l.dash || undefined} d={way(l)} key={`line ${i}`} />)}
      {routes.map((r, i) => <path className="wl-globe__route" data-quiet={(at.has(value) && r.a !== value && r.b !== value) || undefined} style={{ strokeWidth: thickOf(r.flights, most) }} d={way(r)} key={`route ${i}`} />)}
      {/* The chosen one lies over the others. */}
      {[...seen].sort((a, b) => Number(a.code === value) - Number(b.code === value)).map((p) => (
        <g key={p.code}>
          {p.code === value && <circle className="wl-globe__around" cx={p.x} cy={p.y} r="11" />}
          <Mark x={p.x} y={p.y} kind={kinds.get(p.code) ?? 'airport'} size={3.6 + Math.min(3, p.visits / 4)} chosen={p.code === value} />
        </g>
      ))}
      {names.map((n) => <text className="wl-globe__word" x={n.x} y={n.y} textAnchor={n.anchor} data-chosen={n.code === value || undefined} key={n.code}>{n.code}</text>)}
    </g>
  );
}

/** How long a turn takes: to an airport, and for a key or a button. */
const FAR = 700, NEAR = 250;
const KEYS: Record<string, readonly [lat: number, lon: number]> = { ArrowLeft: [0, -TURN], ArrowRight: [0, TURN], ArrowUp: [TURN, 0], ArrowDown: [-TURN, 0] };
const SIZES: Record<string, number> = { '+': STEP, '=': STEP, '-': 1 / STEP };

/** A globe with airports and the routes between them. It is turned by a finger, the mouse or the keys, and never by itself. */
export function Globe({ label, keys, said, signs, larger, smaller, empty, press, onChoose, onOpen, asked = 0, places, routes, lines, kinds, value, head }: GlobeProps) {
  // Until somebody turns it, it stands where all of its airports show.
  const start = useMemo(() => startView(places, routes), [places, routes]), cut = useId(), [turned, setTurned] = useState<View | null>(null), view = turned ?? start;
  const now = useRef(view), aim = useRef<View | null>(null), stop = useRef(() => {}), frame = useRef(onceAFrame()).current;
  const held = useRef<{ id: number; x: number; y: number; from: View; far: boolean; seen: boolean } | null>(null), settled = useRef<string | null>(null);
  now.current = view;
  const stand = () => { stop.current(); frame.drop(); aim.current = null; };
  const turn = (wanted: View, ms: number) => {
    const from = now.current, to = within(wanted);
    stand();
    aim.current = to;
    stop.current = lineClock.run((way) => { if (way >= 1) aim.current = null; setTurned(between(from, to, 1 - (1 - way) ** 3)); }, ms);
  };
  /** From where it is going to, so that a key pressed three times turns it three times as far. */
  const by = (lat: number, lon: number, size = 1) => { const from = aim.current ?? now.current; turn({ lat: from.lat + lat, lon: from.lon + lon, size: from.size * size }, NEAR); };
  const bring = (code: string) => { const to = places.find((p) => p.code === code); if (to && isPlaced(to)) turn({ lat: to.lat, lon: to.lon, size: (aim.current ?? now.current).size }, FAR); };

  // Another airport is chosen, here or in the list: it comes to the middle. What is chosen from the start turns nothing.
  const last = useRef({ value, asked });
  useEffect(() => {
    if (last.current.value === value && last.current.asked === asked) return;
    last.current = { value, asked };
    bring(value);
  });
  useEffect(() => stand, []);

  const down = (e: PointerEvent<HTMLElement>) => {
    if (held.current || e.button > 0) return;
    stand();
    e.currentTarget.setPointerCapture?.(e.pointerId);
    held.current = { id: e.pointerId, x: e.clientX, y: e.clientY, from: now.current, far: false, seen: e.pointerType === 'mouse' };
  };
  const move = (e: PointerEvent<HTMLElement>) => {
    const h = held.current;
    if (!h || h.id !== e.pointerId) return;
    const x = e.clientX - h.x, y = e.clientY - h.y;
    h.far ||= Math.hypot(x, y) > DRAG;
    if (!h.far) return;
    const { width, height } = spotAt(e), degrees = 180 / Math.PI / discOf(width, height, h.from).r;
    // The ground stays under the finger, also far in the north, where a degree of longitude is short.
    frame.draw(() => setTurned(within({ ...h.from, lat: h.from.lat + y * degrees, lon: h.from.lon - (x * degrees) / Math.max(0.3, Math.cos((h.from.lat * Math.PI) / 180)) })));
  };
  const tapped = useRef<{ seen: boolean } | null>(null);
  const up = (e: PointerEvent<HTMLElement>) => {
    if (held.current?.id !== e.pointerId) return;
    tapped.current = held.current.far ? null : held.current;
    held.current = null;
  };
  const choose = (e: Parameters<typeof spotAt>[0]) => {
    const tap = tapped.current, { width, height, ...at } = spotAt(e);
    tapped.current = null;
    const place = tap && width > 0 ? pressed(seenOf(places, now.current, width, height), at) : undefined;
    if (!place) return;
    // A mouse sees what is chosen before it presses. A finger chooses first: also what was chosen from the start.
    const opens = place.code === value && (tap!.seen || settled.current === value);
    settled.current = place.code;
    if (opens && onOpen) return onOpen(place.code);
    if (place.code === value) bring(value); else onChoose(place.code);
  };
  const onKey = (e: KeyboardEvent<HTMLElement>) => {
    if (e.ctrlKey || e.metaKey || e.altKey) return;
    const way = Object.hasOwn(KEYS, e.key) ? KEYS[e.key] : null, size = Object.hasOwn(SIZES, e.key) ? SIZES[e.key] : null;
    if (way) by(way[0], way[1]); else if (size) by(0, 0, size); else if (e.key === 'Enter' && onOpen && places.some((p) => p.code === value)) onOpen(value); else return;
    e.preventDefault();
  };

  const data = useMemo((): Data => ({ places, routes, lines, kinds, value, head }), [places, routes, lines, kinds, value, head]);
  const drawn = useMemo(() => (shown: Data, box: Box) => draw(shown, box, view, cut), [view, cut]);
  return (
    <Chart label={label} data={data} draw={drawn} table={table} height={heightOf} signs={signsOf(signs)} empty={places.length ? undefined : empty ?? ''} turn={{
      press: press.turn, keys, said,
      on: { onPointerDown: down, onPointerMove: move, onPointerUp: up, onPointerCancel: () => { held.current = null; }, onClick: choose, onKeyDown: onKey },
      corner: (
        <div className="wl-globe__size">
          <button type="button" className="wl-globe__button" aria-label={larger} data-press={press.larger} onClick={() => by(0, 0, STEP)}><Icon name="plus" /></button>
          <button type="button" className="wl-globe__button" aria-label={smaller} data-press={press.smaller} onClick={() => by(0, 0, 1 / STEP)}><Icon name="minus" /></button>
        </div>
      ),
    }} />
  );
}
