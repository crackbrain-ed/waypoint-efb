import { useEffect, useLayoutEffect, useMemo, useRef, useState, type CSSProperties, type ReactNode } from 'react';
import { useQuiet } from '../lib/quiet.ts';
import { Choice } from '../form/Choice.tsx';
import { AppStrip, stripSize, type AppStripProps } from '../data/AppStrip.tsx';
import { Aircraft, unitsOf } from './Aircraft.tsx';
import { AwayMark } from './AwayMark.tsx';
import { aheadOf, changed, keysOf, pieces, type Come } from './changed.ts';
import { aircraftBox, besideAircraft, besideRows, between, carried, crowds, cutsOf, drawnOf, EDGE, flownHeight, groundedAt, HIT, isWarning, lastLine, layoutOf, lifted, moves, paceOf, planeLength, planPaths, stretchNow, track, viewBetween, viewOf, type Box, type Drawn, type Frame, type Layout, type LinePicture, type LineStop, type PlacedStop, type Size, type StretchKind, type View } from './geometry.ts';
import { LineActivity, type LineActivityProps } from './LineActivity.tsx';
import { isStill, lineClock, type LineClock } from './lineClock.ts';
import { LineNode } from './LineNode.tsx';
import { BACK, leaving, MOVE, move, turns, wordsAt, type Moment, type Pace } from './move.ts';
import { SectorMark } from './SectorMark.tsx';
import { StepsUnder, stepsSize, type StepsUnderProps } from './StepsUnder.tsx';
import { Stretch } from './Stretch.tsx';

export interface LineProps {
  /** What stands on the line, by places along it. */
  model: LinePicture;
  /** The whole line in one sentence. */
  label: string;
  /** The stretches and the sectors as sentences, in the order of the flight, for who can't see the line. */
  list: readonly string[];
  /** The text of the booked type's shipped drawing; null for a type nobody knows. */
  drawing?: string | null;
  /** The small steps, under the stop with this id or under the aircraft. */
  steps?: (Omit<StepsUnderProps, 'left'> & { under: string }) | null;
  /** The signs of the apps, under the stop with this id. On a phone they are there only when one has failed. */
  apps?: (Omit<AppStripProps, 'starting'> & { id: string }) | null;
  /** What is at work, by places along the line. */
  activity?: ({ kind: Exclude<LineActivityProps['kind'], 'route'>; work: boolean } & { from: number; to: number; doneAt?: number | null }) | null;
  /** How much of the route between the two airports of the foot is there, 0 to 1. It stays, dimmed, once it is whole, for as long as it is given. */
  route?: number | null;
  /** Where in the flight the page is: with another stage all of it moves as one. Without it only the readings move the aircraft. */
  moment?: Moment | null;
  /** Another part of the line than the flight's own, for a look: all of it, or after the flight one leg. The room stays as it is. */
  look?: LinePicture['camera'] | null;
  /** The choice of the view, over the left end of the line. Null: its room is kept. */
  views?: ReactNode;
  still?: boolean;
  clock?: LineClock;
  /** What else stands on the line, drawn under it: the wind, the light. `steps` is where the small steps stand, which hide what is under them. */
  children?: (view: View, steps: { left: number; right: number; top: number } | null, taken: readonly Box[], at: number) => ReactNode;
}

const LOOKS: Partial<Record<StretchKind, string>> = { flown: 'flown', flownOffline: 'away', aheadAtc: 'ahead', aheadNoAtc: 'none', aheadUnknown: 'unknown' };

/** So much of a stop that stays of the plan is seen. */
const LEFT = 0.8;
/** On a leg the picture is wider than the leg, and two pixels are little for the larger aircraft: a still one then moves by them. */
const NEAR = 3.2;
const sameFrame = (a: Frame, b: Frame) => a.from === b.from && a.to === b.to && a.ground === b.ground && a.tall === b.tall && a.plane === b.plane;
const same = (a: Drawn, b: Drawn) => a.at === b.at && a.pitch === b.pitch && a.from === b.from && a.to === b.to && a.rise === b.rise;

/** What stands there: for the next reading, and for a page that takes the place of this one. */
interface Stood { moment: Moment | null; drawn: Drawn; frame: Frame | null; stops: readonly LineStop[]; height: ((at: number) => number) | null; laid: Laid | null; /** Where it was seen to leave its line. */ forks: Set<string> }
/** Where everything stands once nothing moves. It is worked out with a reading, never on the way. */
interface Laid { model: LinePicture; view: View; all: Layout }
const left = leaving<Stood>();
/** `lift`: so much higher the aircraft was on the line it left, which goes on the way to the new one, `bare`: so much of a new branch was still to grow, and `unseen`: so much of the plan beside it was still to come. `turn`: so many milliseconds of the move to another stage are gone. `back`: it goes back. `old`: the stops as they were before it, and `before` where everything stood. `whole`: so long the move takes. */
interface Way extends Stood { window: string; to: Drawn; placed: boolean; pace: Pace | null; run: number; start: Drawn; from: Frame | null; along: number; turn: number | null; whole: number; lift: number; bare: number; unseen: number; back: boolean; old: ReadonlyMap<string, LineStop>; before: Laid | null }

const windowNow = () => { const { clientWidth, clientHeight } = document.documentElement; return `${clientWidth} ${clientHeight}`; };

/** How much of the old words and of the new ones is there on the way. */
const wordsOf = ({ turn, whole }: Way) => wordsAt(turn === null ? MOVE : (turn * MOVE) / whole);
const forksIn = (stops: readonly LineStop[]) => stops.flatMap((s) => (/^(rejected|around|turn)/.test(s.id) ? [`${s.icon} ${s.time}`] : []));
/** The way from what was drawn to the newest reading. What is drawn at once is drawn once. */
function useWay(now: Drawn, stops: readonly LineStop[], moment: Moment | null, placed: boolean, width: number, still: boolean, clock: LineClock, height: (at: number) => number): Way {
  const [, again] = useState(0), kept = useRef<Way>(undefined);
  if (!kept.current) {
    const found = left.found(), was = found ?? { moment, drawn: now, frame: null, stops, height, laid: null, forks: new Set(forksIn(stops)) };
    kept.current = { ...was, window: windowNow(), to: was.drawn, start: was.drawn, placed, pace: null, run: 0, from: null, along: 1, turn: null, whole: MOVE, lift: 0, bare: 0, unseen: 0, back: false, old: new Map(), before: null };
  }
  // Another leg is a move of its own, also within a stage, and a branch that comes. Of a flight that is over nothing grows.
  const way = kept.current, one = way.moment?.flight === moment?.flight, moved = moves(way.to, now), forks = forksIn(stops), comes = one && !!moment && now.part !== 'whole' && !forks.every((f) => way.forks.has(f)), turned = comes || turns(way.moment, moment) || (!!now.part && !!moment && one && moved), view = windowNow(), on = way.turn !== null && !turned && placed && one && now.at >= way.drawn.at && !moved;
  if (on && !same(way.to, now)) {
    // A reading on the way to another stage: the move goes on, to where the aircraft is now, and from where it is drawn.
    const from = (drawn: number, to: number) => (drawn - to * way.along) / (1 - way.along);
    Object.assign(way, { to: now, start: { ...way.start, at: from(way.drawn.at, now.at), pitch: from(way.drawn.pitch, now.pitch) } });
  } else if (turned || !same(way.to, now)) {
    const goes = placed && way.placed && (!way.moment || !moment || one), pace = paceOf(way.drawn, now, { placed: goes, width, turned, looks: !turns(way.moment, moment) });
    way.pace = goes && !turned && way.turn !== null && way.back ? { ms: Math.max(BACK, way.whole - way.turn) } : pace;
    if (turned) {
      const half = wordsOf(way).fills < 0.5, { old } = way;
      way.old = new Map(way.stops.map((s) => [s.id, (half && old.get(s.id)) || s]));
      Object.assign(way, { turn: 0, whole: pace?.ms ?? MOVE, back: now.at < way.drawn.at, before: half ? way.before : way.laid });
    }
    way.lift = way.lift * (1 - way.along) + (way.height ?? height)(way.drawn.at) - height(way.drawn.at);
    Object.assign(way, { to: now, start: way.drawn, from: way.frame, bare: comes ? 1 : way.bare * (1 - way.along), unseen: comes && !way.laid?.all.plan ? 1 : way.unseen * (1 - way.along), along: 0, run: way.run + 1 });
  }
  // What it goes on from was drawn for the window as it was, and a page without a stage takes no move over.
  if (still || !placed || !clock.moves() || way.window !== view || (way.turn !== null && !moment)) Object.assign(way, { pace: null, run: way.pace ? way.run + 1 : way.run });
  if (!way.pace) Object.assign(way, { drawn: now, turn: null, lift: 0, bare: 0, unseen: 0, before: null });
  way.forks = new Set([...(one ? way.forks : []), ...forks]);
  Object.assign(way, { window: view, moment, placed, stops, height });
  useLayoutEffect(() => {
    if (!way.pace) return;
    const { turn } = way;
    return move(clock, (along, ms) => {
      Object.assign(way, { along, drawn: between(way.start, way.to, along), turn: turn === null ? null : turn + ms, ...(along === 1 && { pace: null }) });
      again((n) => n + 1);
    }, way.pace);
  }, [way, way.run, placed, still, clock]);
  useLayoutEffect(() => () => left.leave(way), [way]);
  return way;
}

/** How much of the line is in the picture: the part the flight is on, or all of it from one airport to the next. */
export const LineViews = ({ leg, words, onPick }: { leg: boolean; words: { label: string; phase: string; leg: string }; onPick: (leg: boolean) => void }) => (
  <Choice small label={words.label} value={leg ? 'leg' : 'phase'} press="line.whole" onPick={(id) => onPick(id === 'leg')} options={[{ id: 'phase', text: words.phase }, { id: 'leg', text: words.leg }]} />
);

/** The whole flight as one line, from Book to the gate at the arrival, with the aircraft, ATC, warnings and the steps of what is at work. */
export function Line(given: LineProps) {
  const place = useRef<HTMLDivElement>(null), [measured, setSize] = useState<Size & { axis: number }>({ width: 0, height: 0, axis: 0, edge: 0 });
  const model = { ...given.model, nodes: besideRows(given.model.nodes, given.steps?.steps) }, props = { ...given, model }, { list, still = isStill(), look, steps } = props;
  const chosen = given.views !== undefined, size = useMemo(() => ({ ...measured, views: chosen }), [measured, chosen]);
  // Steps whose stop is not looked at stand under no other.
  const seen: LinePicture = look ? { ...model, camera: look } : model, hung = steps && look?.part === 'leg' && model.nodes.find((n) => n.id === steps.under), shown = hung && (hung.at < look!.from || hung.at > look!.to) ? null : steps;
  const measure = () => {
    const { clientWidth: width, clientHeight: height } = place.current!, style = window.getComputedStyle(place.current!), read = (name: string) => parseFloat(style.getPropertyValue(name)), axis = read('--wl-size-axis') || 199, edge = read('--wl-space-page') || 40, free = freeOf(place.current!);
    setSize((was) => (was.width === width && was.height === height && was.free === free && was.axis === axis && was.edge === edge ? was : { width, height, free, axis, edge }));
  };
  // The room changes with the window and with what stands over and under the line: a report shown as it was sent makes the foot higher.
  useLayoutEffect(measure);
  useEffect(() => {
    window.addEventListener('resize', measure);
    // A foot that grows without the line being drawn anew, such as when the typeface comes in.
    const sizes = typeof ResizeObserver === 'undefined' ? null : new ResizeObserver(measure);
    sizes?.observe(place.current!);
    return () => { window.removeEventListener('resize', measure); sizes?.disconnect(); };
  }, []);
  // So high that the small steps end in it: what stands under the line begins after them.
  const least = props.steps && size.width > 0 ? leastFor(props, size) : undefined;
  return (
    <div className="wl-line__room" ref={place} style={{ minHeight: least }} data-wl-motion={still ? 'still' : undefined}>
      {size.width > 0 && size.height > 0 && <Picture {...props} model={seen} steps={shown} size={size} />}
      {given.views && <div className="wl-line__views" data-align="left">{given.views}</div>}
      <div className="wl-said wl-line__said">
        <ul>{list.map((text) => <li key={text}>{text}</li>)}</ul>
        <ul>{model.nodes.filter((n) => !n.press).map((n) => <li key={n.id}>{nodeWords(n, model.words)}</li>)}</ul>
      </div>
    </div>
  );
}

/** The height the page has for the line without what the small steps ask for: what that makes the page scroll is taken away again, down to the least the place has. */
function freeOf(room: HTMLElement): number {
  const height = room.clientHeight, place = room.parentElement!;
  if (!(height <= parseFloat(room.style.minHeight))) return height;
  let page: HTMLElement | null = place;
  while (page && !/auto|scroll/.test(getComputedStyle(page).overflowY)) page = page.parentElement;
  return page ? Math.min(height, Math.max(parseFloat(getComputedStyle(place).minHeight) || 0, height - Math.max(0, page.scrollHeight - page.clientHeight))) : height;
}

/** So much the line has over it, for the aircraft: a small one on a phone, and at the least the part of a large one that is over the line. */
const HEADROOM = { wide: 44, small: 34 };
/** The least height that has room for the small steps, without the press that is among the buttons over the line as well. It does not depend on the height there is. */
function leastFor({ model, steps, drawing = null }: LineProps, { width, edge }: Size): number {
  const hanging = { under: steps!.under, ...stepsSize({ ...steps!, steps: steps!.steps.map(({ press, ...s }) => s) }) }, now = drawnOf(model);
  let height = 0;
  for (let pass = 0; pass < 8; pass++) {
    // The line is lifted for the steps where it has to be, but not so far that the aircraft on it is cut off.
    const room = { width, height, edge }, view = viewOf(model, now, room, hanging), low = Math.max(0, Math.min(Math.max(view.small ? HEADROOM.small : HEADROOM.wide, planeLength(view, unitsOf(drawing) || 376) * view.plane * 0.28), viewOf(model, now, room).ground) - view.ground);
    const at = layoutOf(model, now, view, hanging, unitsOf(drawing) || undefined).steps, need = at ? Math.ceil(at.top + low + hanging.height + EDGE) : 0;
    if (need <= height) break;
    height = need;
  }
  return height;
}

/** A stop as words: its name, its last line, where it stands. */
const nodeWords = (n: LinePicture['nodes'][number], words: LinePicture['words']) => [...new Set([n.label, lastLine(n, words), words.states[n.state]])].filter(Boolean).join(', ');

/** What has come since the line was first drawn, such as where a station went online. */
function useCome(stretches: LinePicture['stretches']): Come[] {
  const seen = useRef<{ of: LinePicture['stretches']; come: Come[] } | null>(null);
  if (seen.current?.of !== stretches) seen.current = { of: stretches, come: seen.current ? changed(aheadOf(seen.current.of), aheadOf(stretches), seen.current.come) : [] };
  return seen.current.come;
}

function Picture({ model: told, label, drawing = null, steps: given, apps, activity, route, moment = null, look, still = isStill(), clock = lineClock, children, size }: LineProps & { size: Size & { axis: number } }) {
  // Its stops are always the new ones: they carry the presses.
  const { nodes, ...rest } = told, model: LinePicture = { ...useQuiet(rest, still && size.width > 0 ? ((rest.camera.to - rest.camera.from) * (rest.camera.part === 'leg' ? NEAR : 1)) / size.width : 0), nodes };
  const { aircraft } = model, way = useWay(drawnOf(model), nodes, moment, aircraft.placed, size.width, still, clock, flownHeight(model)), now = way.drawn, turn = wordsOf(way), { fills } = turn;
  const units = unitsOf(drawing) || undefined, laid = (steps: LineProps['steps']) => {
    const hanging = steps ? { under: steps.under, ...stepsSize(steps) } : null, view = viewOf(model, way.to, size, hanging), all = layoutOf(model, way.to, view, hanging, units, apps && (!view.small || apps.apps.some((a) => a.state === 'failed')) ? { under: apps.id, ...stripSize(apps.apps, apps.max) } : null);
    return { steps, hanging, view, all, over: !!all.steps && !!hanging && all.steps.top + hanging.height > size.height };
  };
  // Where the list has no room with its press, the press is only among the buttons over the line: it is the same one.
  const { steps, hanging, view: goes, all: goal } = useMemo(() => { const fits = laid(given); return given && fits.over ? laid({ ...given, steps: given.steps.map(({ press, ...s }) => s) }) : fits; }, [told, size, given, apps, units]);
  // The camera is the first of the two that stands: it is then at once where it goes.
  const view = way.pace && way.from && !clock.stands('camera') && !sameFrame(way.from, goes.frame) ? viewBetween(way.from, goes, way.along) : goes, all = carried(goal, goes, view);
  Object.assign(way, { frame: view.frame, laid: { model, view: goes, all: goal } });
  // The old words go where they stood, and then the new ones come. What reads the same at the same side of its mark stays.
  const was = way.before && carried(way.before.all, way.before.view, view), late = !was || !turn.out, shown = late ? all : was, other = late ? was : all, shows = !was ? undefined : late ? turn.in : turn.out;
  const asBefore = (s: PlacedStop) => other?.stops.some((o) => o.stop.id === s.stop.id && o.look === s.look && o.look !== 'dot' && o.last === s.last && o.stop.label === s.stop.label && Math.abs(o.wordY - o.y - s.wordY + s.y) < 1 && Math.abs(o.wordsX - o.x - s.wordsX + s.x) < 1);
  const bare = way.bare * (1 - way.along), unseen = way.unseen * (1 - way.along), plane = view.plane > 0 ? aircraftBox(model, view, now.at, units) : null, grown = now.at + (view.frame.to - now.at) * (1 - bare);
  const { x, y } = view, come = useCome(model.stretches), newKey = keysOf();
  const lines = model.stretches.map((s, i) => ({ ...besideAircraft(stretchNow(bare && !isWarning(s.kind) ? { ...s, to: Math.min(s.to, Math.max(aircraft.at, grown)) } : s, aircraft.at, now.at), now.at, view, plane, all.stops), words: late ? all.stretches.get(i) : undefined, i }));
  const begins = !view.fadesIn && !!view.ends?.left, ending = Math.max(...model.stretches.map((s) => s.to), ...model.nodes.map((n) => n.at)), on = (at: number) => ({ x: x(at), y: y(at) }), startX = x(model.start), grounded = groundedAt(model, view, now.at);
  // On a phone one airport is shown, so the route spans the page.
  const side = view.small ? view.width * 0.1 : size.axis, end = view.width - side, foot = size.height - 8, lift = view.width < 812 ? 190 : 100;
  // The route stands with its aircraft under the steps, or is not drawn.
  const under = all.steps && hanging ? all.steps.top + hanging.height : view.ground + 60, room = Math.min(lift, (foot - under - 20) * 2);
  // A stop near the edge of the window has the whole of its button in it, and none reaches over the presses above the line.
  // The list of a stop that is looked at stands beside the place it goes to.
  const pressed = (look?.part === 'leg' ? goal : all).stops.filter((s) => s.stop.press), unplaced = model.nodes.filter((n) => n.press && !pressed.some((s) => s.stop.id === n.id)), up = lifted(pressed), whole = (left: number) => Math.min(size.width - HIT / 2, Math.max(HIT / 2, left));
  const places = pressed.map(({ x: left, y: top }, i) => ({ x: whole(left), y: Math.max(HIT / 2, up[i] ? top - HIT / 2 : top) })), crowd = crowds(places).map((all) => all.map((i) => pressed[i].stop.id));
  // A stop that leaves the picture with the focus on it gives it to the nearest that stays.
  const svg = useRef<SVGSVGElement>(null), focused = document.activeElement?.matches('.wl-line__press') ? parseFloat((document.activeElement as HTMLElement).style.left) : null;
  useLayoutEffect(() => {
    if (focused === null || document.activeElement !== document.body) return;
    const off = (e: HTMLElement) => Math.abs(parseFloat(e.style.left) - focused);
    [...svg.current!.parentElement!.querySelectorAll<HTMLElement>('.wl-line__press')].sort((a, b) => off(a) - off(b))[0]?.focus({ preventScroll: true });
  });
  return (
    <>
      <svg ref={svg} className="wl-line" data-flight={aircraft.at >= 0} role="img" aria-label={label} style={{ '--wl-line-in': view.fadesIn ? 'var(--wl-size-fade)' : '0%', '--wl-line-out': view.fadesOut ? 'var(--wl-size-fade)' : '0%' } as CSSProperties}>
        {children?.(view, all.steps && hanging && { left: all.steps.flip ? all.steps.left + all.steps.width - Math.min(all.steps.width, hanging.width) : all.steps.left, right: all.steps.left + (all.steps.flip ? all.steps.width : Math.min(all.steps.width, hanging.width)), top: all.steps.top }, all.taken, now.at)}
        {model.left && goal.plan && <g opacity={unseen ? Math.min(1, 2 * (1 - unseen)) : undefined}>{planPaths(view, model.left, cutsOf(goal, goes, view, plane)).map(({ d, share }, i) => <path key={i} className="wl-line__path wl-line__path--left" d={d} strokeOpacity={share} />)}</g>}
        {lines.flatMap(({ kind, from, to, i }) => (LOOKS[kind] ? pieces({ kind, from, to }, come).map((p, j) => { const d = track(view, p.from, p.to); return d && <path key={p.id ? newKey(p.id) : `${i} ${j}`} className={`wl-line__path wl-line__path--${LOOKS[kind]}`} data-new={p.id !== undefined || undefined} d={d} />; }) : []))}
        {startX >= 0 && startX <= view.width && <circle className="wl-line__start" data-done={now.at > model.start} cx={Math.max(startX, 7)} cy={y(model.start)} r="5" data-align={begins && !model.nodes.some((n) => n.at === model.start) ? 'left' : undefined} />}
        {!!route && foot - under > 28 && <LineActivity kind="route" share={route} drawing={drawing} work={false} still={still} lift={room} from={{ x: side, y: foot }} to={{ x: end, y: foot }} />}
        {activity && <LineActivity {...activity} still={still} from={on(activity.from)} to={on(activity.to)} doneAt={activity.doneAt == null ? null : on(activity.doneAt)} />}
        {shown.points.map(({ mark, x: px, y: py, words }) => mark.at > now.at && <g opacity={shows} key={`${mark.at} ${mark.label}`}><circle className="wl-line__point" cx={px} cy={py} r="3" />{words && <text className="wl-line__word" x={words.x} y={words.y}>{words.text}</text>}</g>)}
        {[...shown.stops, ...(other?.stops.filter((o) => !shown.stops.some((s) => s.stop.id === o.stop.id)) ?? [])].flatMap((s) => {
          const align = begins && s.stop.at === model.start ? 'left' : !view.fadesOut && view.ends?.right && s.stop.at === ending && now.at < ending ? 'right' : undefined, old = late && fills < 1 && way.old.get(s.stop.id), gone = !shown.stops.includes(s), said = gone ? 0 : asBefore(s) ? undefined : shows, node = (more: Partial<Parameters<typeof LineNode>[0]>) => <LineNode key={s.stop.id + (more.stop ? ' ' : '')} {...s} align={align} said={said} {...more} />;
          if (old && old.state !== s.stop.state) return [node({ stop: old, last: lastLine(old, model.words), share: 1 - fills }), node({ share: fills })];
          return [node({ share: gone ? 1 - fills : was && !was.stops.some((o) => o.stop.id === s.stop.id) ? fills * (s.faint ? LEFT : 1) : s.faint && LEFT })];
        })}
        {lines.map(({ kind, words, i }) => words && !isWarning(kind) && (kind === 'flownOffline' ? <Stretch key={i} kind="offline" words={words} /> : <text key={i} className="wl-line__word" x={words.x} y={words.y} opacity={shows}>{words.text}</text>))}
        {shown.sectors.map((s) => s.mark.at > now.at && <SectorMark key={`${s.mark.at} ${s.mark.label}`} {...s} said={shows} />)}
        {all.away && <AwayMark {...all.away} soon={model.away?.soon} />}
        {lines.map(({ kind, from, to, words, i }) => isWarning(kind) && <Stretch key={i} kind={kind as 'turbulence' | 'storms'} path={track(view, from, to, true)} words={words} />)}
        {view.plane > 0 && (
          <Aircraft drawing={drawing} length={planeLength(view, units ?? 376) * view.plane} x={x(now.at)} y={y(now.at) - way.lift * (1 - way.along) * view.frame.tall} pitch={now.pitch} gear={aircraft.gear} grounded={grounded} dim={aircraft.dim || !aircraft.placed} />
        )}
      </svg>
      {/* All over the list of the small steps, which has the room under them. */}
      {pressed.map(({ stop }, i) => (
        <button key={stop.id} type="button" className="wl-line__press" data-press={stop.press!.id} data-stop={stop.id} data-crowd={crowd[i].join(' ') || undefined} aria-label={nodeWords(stop, model.words)} {...(stop.press!.open !== undefined && { 'aria-haspopup': 'dialog', 'aria-expanded': stop.press!.open })}
          style={{ left: places[i].x, top: places[i].y, zIndex: up[i] ? 1 : 2 }} onClick={(e) => stop.press!.run(e.currentTarget, crowd[i])} />
      ))}
      {unplaced.length > 0 && <ul className="wl-said" style={{ top: 0 }}>{unplaced.map((n) => <li key={n.id}>{nodeWords(n, model.words)}</li>)}</ul>}
      {apps && all.apps && <div className="wl-line__apps" style={all.apps}><AppStrip {...apps} /></div>}
      {steps && all.steps && (
        <div className="wl-line__steps" style={{ top: all.steps.top, maxWidth: all.steps.width, ...(all.steps.flip ? { right: view.width - all.steps.left - all.steps.width } : { left: all.steps.left }) }}>
          <StepsUnder {...steps} left={all.steps.flip} />
        </div>
      )}
    </>
  );
}
