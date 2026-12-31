// Which part of the line is in the picture: the leg the flight is on, from the last stop it passed to the next one. The picture adds the room beside it.
import type { Snapshot } from '../state.ts';
import { live } from '../wire/select.ts';
import type { StageDrawing } from './model.ts';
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
  if (!last) return null;
  if (last.id === 'stand' && passed.length > 1) return [passed.at(-2)!.at, last.at];
  const end = ahead.find((n) => n.at >= needs) || ahead.at(-1), next = end ? end.at : open && last.at + open;
  return next ? [last.at, next] : null;
}

/** The next station is one to call so soon, in minutes. */
const SOON = 5, soonOf = (s: Snapshot) => (live.atcNext(s) || []).filter((r) => r.minutes !== null && r.minutes <= SOON);
export function cameraOf(s: Snapshot, nodes: readonly LineNode[], { at, placed }: Place, marks: readonly LineMark[], ground?: boolean): Camera {
  const flies = placed && !!live.plan(s) && at >= gateAt.off;
  if (flies && at >= gateAt.on) return WHOLE;
  const call = marks.filter((m) => soonOf(s).length > 0 && m.kind === 'sector' && m.at > at).slice(0, 1);
  const needs = Math.max(at, ...call.map((m) => m.at), ...warningStretch(s, at).map((w) => w.from)), leg = flies && legOf(nodes, at, needs), [from, to] = leg || partAt(at, ground);
  return { from, to, rise: 0.75, part: leg ? 'leg' : undefined, needs: leg && needs > at ? needs : undefined };
}

/** So long a view stays, in milliseconds, and so far past its end the aircraft may be. */
const STAYS = 30000, PAST = 0.1;
/** The view as the page has it: two never follow each other so soon but for what the pilot has to see. */
export function heldView(s: Snapshot, { camera, aircraft: { at } }: Pick<LineModel, 'camera' | 'aircraft'>, fork: LineModel['fork'], last: LastPlace | null | undefined): Camera {
  const was = last && last.flight === live.flightId(s) && last.view, gone = fork && fork.air.at(-1);
  if (!was || camera.part !== 'leg' || was.part !== 'leg' || camera.needs || !(Date.parse(live.now(s)) - Date.parse(was.since) < STAYS)) return camera;
  // Where the pilot said that it goes elsewhere the new airport is there at once.
  return (!gone || gone.kind === 'around') && at >= was.from && at <= was.to + PAST * (was.to - was.from) ? { ...camera, from: was.from, to: was.to } : camera;
}
/** What the page keeps of it. Before the first one there is nothing to glide from. */
export const viewKept = (s: Snapshot, { camera: { from, to, part } }: Pick<LineModel, 'camera'>, was: LastPlace | null): LastPlace['view'] =>
  (was && was.view && was.view.from === from && was.view.to === to ? was.view : { from, to, part, since: was ? live.now(s) : '' });

/** What the pilot has to see on the line now. Another one than before ends a look at the whole flight. */
export function newsOf(s: Snapshot, { picture: { model: { camera } }, going, calls, sentence, step, over = [] }: Pick<StageDrawing, 'picture' | 'going' | 'calls' | 'sentence' | 'step' | 'over'>): string[] {
  // Without its figures, which may count on while it is asked.
  const asked = [step?.asks ? sentence : null, ...[sentence, ...[...(step?.questions ?? []), ...over].map((q) => q.sentence)].filter((x) => x?.tone === 'turn')].map((x) => x?.text.replace(/\d+/g, ''));
  const w = live.warning(s), to = live.goingTo(s);
  return [`${live.flightId(s)} ${live.stage(s)} ${camera.from} ${camera.to}`, ...asked.map((x) => x ?? ''), w ? `${w.kind} ${w.near}` : '', calls ? 'call' : '', going ? going.key : '', to ? `to ${to.airport}` : '', ...soonOf(s).map((r) => r.callsign)].filter(Boolean);
}

/** After the flight: how it got to a stop, from the one before it. The stand and Off blocks have the way to the first take-off. */
export function legTo(nodes: readonly Pick<LineNode, 'id' | 'at'>[], id: string | null): Camera | null {
  const at = nodes.find((n) => n.id === id)?.at, gates = nodes.filter((n) => /^(off|to|ld|on|turn|around|rejected|stand$)/.test(n.id));
  if (at === undefined || !gates.length) return null;
  const ends = gates[0].id === 'off' ? gates.slice(1) : gates, to = ends.find((n) => n.at >= at)?.at ?? at, from = at > gates[0].at ? gates.filter((n) => n.at < to).at(-1)!.at : nodes[0].at;
  return to > from ? { from, to, rise: 0.75, part: 'leg' } : null;
}
