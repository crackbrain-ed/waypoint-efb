// Which part of the line is in the picture: the leg the flight is on, from the last stop it passed to the next one. The picture adds the room beside it.
import type { Snapshot } from '../state.ts';
import { live } from '../wire/select.ts';
import { gateAt, warningStretch, type LineMark, type LineModel, type LineNode, type Place } from './linePlace.ts';
import type { LastPlace } from './values.ts';

type Camera = LineModel['camera'];
/** Without a leg: before Off blocks, without a plan, and where the aircraft can't be placed. */
export const partAt = (at: number, ground?: boolean) => (ground ? (at > gateAt.to ? [11.5, 15.9] : [-1.4, 3]) : at < gateAt.toc ? [-0.2, 7] : at < gateAt.tod ? [5, 12.9] : [8.7, 16.5]);
/** A flight that is over has no next stop. */
export const WHOLE: Camera = { from: -1.3, to: 15.9, rise: 1.05, part: 'whole' };

/** `needs`: the pilot has to see this place, so the leg goes on to the stop after it. `open`: so long it is while nobody knows the next stop. */
export function legOf(nodes: readonly Pick<LineNode, 'id' | 'at' | 'state'>[], at: number, needs = at, open = 0): [number, number] | null {
  const ends = nodes.filter((n) => /^(off|to|ld|on|turn|around|rejected|stand)/.test(n.id));
  // On the runway the take-off is still to come.
  const isPassed = (n: typeof ends[number]) => n.at <= at && (n.id === 'to' ? n.state === 'done' : n.state !== 'ahead'), passed = ends.filter(isPassed), last = passed.at(-1), ahead = ends.filter((n) => !isPassed(n));
  if (last?.id === 'stand' && passed.length > 1) return [passed.at(-2)!.at, last.at];
  const next = (ahead.find((n) => n.at >= needs) ?? ahead.at(-1))?.at ?? (last && open && last.at + open);
  return last && next ? [last.at, next] : null;
}

/** The next station is one to call so soon, in minutes. */
const SOON = 5;
export function cameraOf(s: Snapshot, nodes: readonly LineNode[], { at, placed }: Place, marks: readonly LineMark[], ground?: boolean): Camera {
  const flies = placed && !!live.plan(s) && at >= gateAt.off;
  if (flies && at >= gateAt.on) return WHOLE;
  const call = live.atcNext(s)?.some((r) => r.minutes !== null && r.minutes <= SOON) ? marks.find((m) => m.kind === 'sector' && m.at > at)?.at : undefined;
  const needs = Math.max(at, call ?? at, ...warningStretch(s, at).map((w) => w.from)), leg = flies ? legOf(nodes, at, needs) : null, [from, to] = leg ?? partAt(at, ground);
  return { from, to, rise: 0.75, ...(leg && { part: 'leg', ...(needs > at && { needs }) }) };
}

/** So long a view stays, in milliseconds, and so far past its end the aircraft may be. */
const STAYS = 30000, PAST = 0.1;
/** The view as the page has it: two never follow each other so soon but for what the pilot has to see. */
export function heldView(s: Snapshot, { camera, aircraft: { at } }: Pick<LineModel, 'camera' | 'aircraft'>, fork: LineModel['fork'], last: LastPlace | null | undefined): Camera {
  const was = last?.flight === live.flightId(s) ? last?.view : undefined;
  if (camera.part !== 'leg' || was?.part !== 'leg' || camera.needs || !(Date.parse(live.now(s)) - Date.parse(was.since) < STAYS)) return camera;
  // Where the pilot said that it goes elsewhere the new airport is there at once.
  return (fork?.air.at(-1)?.kind ?? 'around') === 'around' && at >= was.from && at <= was.to + PAST * (was.to - was.from) ? { from: was.from, to: was.to, rise: was.rise, part: 'leg' } : camera;
}
/** What the page keeps of it. Before the first one there is nothing to glide from. */
export const viewKept = (s: Snapshot, { camera: { from, to, rise, part } }: Pick<LineModel, 'camera'>, was: LastPlace | null): LastPlace['view'] =>
  (was?.view && was.view.from === from && was.view.to === to ? was.view : { from, to, rise, part, since: was ? live.now(s) : '' });
