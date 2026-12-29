// What stands around the form before a flight: the stops on the line, the two airports in the foot, the way between them and the light.
import type { EventsFlight } from '../events.ts';
import type { SetupView, Snapshot } from '../state.ts';
import { withRole, type Role } from '../tools.ts';
import type { FlightKind, ScenarioId } from '../viewModel.ts';
import { say } from '../wire/names.ts';
import { live, setup } from '../wire/select.ts';
import { stopAt } from './before.ts';
import { betweenAirports, type Way } from './between.ts';
import type { Form, FormFly } from './form.ts';
import type { StageHead } from './head.ts';
import { heightsBefore, type Ends, type Heights } from './light.ts';
import type { LineModel, LineNode, StopId } from './linePlace.ts';
import { netShort, netWords, type NetState } from './net.ts';
import { pictureOf } from './picture.ts';

interface LineTold { /** How the first stop stands, where something is done there before a Dispatch. */ book: LineNode['state']; s: Snapshot; kind: FlightKind; online: boolean; scenario: ScenarioId; type: string | null; hhmm: string | null; planMade: boolean; /** How many apps wayPoint starts; null while nobody knows. */ apps: number | null }

/** The setup as the form uses it. The pilot's name is for the PC's own window only: a device is never given one, and none is kept if it were. */
export const fromSetup = (view: SetupView | null, place: 'pc' | 'device'): { name: string | null; apps: number | null } => {
  const run = view && setup.starting(view);
  return { name: (view && place === 'pc' && setup.callMe(view)) || null, apps: !run ? null : run.on ? run.tools.filter((t) => t.start).length : 0 };
};

const looks: Record<StopId, { icon: string; label: string; role?: Role }> = {
  book: { icon: 'ticket', label: 'Book', role: 'airline' }, plan: { icon: 'route-plane', label: 'Plan', role: 'planner' }, file: { icon: 'globe', label: 'File', role: 'network' },
  start: { icon: 'power', label: 'Launch' }, connect: { icon: 'headset', label: 'Connect', role: 'client' },
};
const AHEAD = { airline: 1.4, planned: 2, free: 2 }, first = { airline: 'book', planned: 'plan', free: 'start' } as const;
/** The whole line of the evening, from the first stop to off blocks, always in the same picture. */
const CAMERA = { from: -11.75, to: 1.4, rise: 0.5 };

function lineBefore({ s, book, kind, online, scenario, type, hhmm, planMade, apps }: LineTold): LineModel {
  const ids: StopId[] = [...(kind === 'airline' ? ['book' as const] : []), ...(kind === 'free' ? [] : ['plan' as const]), ...(online ? ['file' as const] : []), 'start', ...(online ? ['connect' as const] : [])];
  const off = live.needs(s)?.[scenario] ?? [], nodes = ids.map((id): LineNode => {
    const { role, ...look } = looks[id], out = !!role && off.includes(withRole(role)), made = id === 'plan' && planMade;
    const note = made ? 'made already' : out ? 'plugin off' : role ? say(`{${role}}`) : apps === null ? 'your apps' : apps === 0 ? 'no apps' : apps === 1 ? '1 app' : `${apps} apps`;
    return { id, at: stopAt[id], ...look, note, time: null, state: made ? 'done' : id === 'book' ? book : 'ahead', above: false, ...(out && { yours: true }) };
  });
  const start = stopAt[first[kind]] - AHEAD[kind];
  return {
    nodes: [...nodes, { id: 'off', at: 0, icon: 'off-blocks', label: 'Off blocks', note: kind === 'free' || !hhmm ? null : `${hhmm}Z`, time: null, state: 'ahead', above: false }], start, heights: [], stretches: [{ from: start, to: 0, kind: 'aheadUnknown', label: null }], marks: [], away: null, own: null, winds: [],
    // With a booking there already the aircraft has passed that stop.
    aircraft: { at: book === 'done' ? stopAt.book + 0.1 : start, placed: true, pitch: 0, type, gear: true, dim: false }, camera: CAMERA,
  };
}

/** The head of a flight that is not there yet: what was chosen so far. */
function headBefore(form: Form, { callsign, airline, type }: { callsign: string; airline: string | null; type: string | null }): Partial<StageHead> {
  return { callsign: callsign || null, from: form.to ? form.from : null, to: form.to, free: null, meta: [airline, type].filter(Boolean).join(', ') };
}
const netBefore = (nets: Form['nets']): { state: NetState; text: string; short?: string } | null => { const state = !nets ? null : nets.value === 'online' ? 'notYet' : 'offline'; return state && { state, text: netWords[state], short: netShort[state] }; };

/** One airport of the foot. The core reads no weather before a flight, so nothing is said of it but when it comes, once for the two. */
interface PlaceBefore { end: 'from' | 'to'; icao: string; word: string | null; icon: null; age: null; none: string | null; sent: null; sentAs: 'METAR'; differs: null; cells: []; picture: object; first: boolean; city: 'dim'; onLine: null }
function footBefore({ from, to }: Pick<Form, 'from' | 'to'>, town: (code: string) => string | null, planned: boolean): PlaceBefore[] {
  const one = (end: 'from' | 'to', icao: string | null): PlaceBefore[] => (icao?.length === 4 ? [{ end, icao, word: town(icao), icon: null, age: null, none: planned && (end === 'from' || !from) ? 'Weather comes after Dispatch' : null, sent: null, sentAs: 'METAR', differs: null, cells: [], picture: {}, first: end === 'from' || !from, city: 'dim', onLine: null }] : []);
  return [...one('from', from), ...one('to', to)];
}

/** The way between the two, and the light at the time chosen: at the departure when it leaves, at the arrival when it lands. */
function wayBefore(s: Snapshot, ends: Ends, minutes: number | null, off: string | null): { between: Way | null; heights: Heights | null } {
  const now = Date.parse(live.now(s)), at = off ? Date.parse(off) : now;
  return { between: ends.from && ends.to ? betweenAirports(s, ends, minutes) : null, heights: ends.from ? heightsBefore(s, ends, at, minutes === null ? null : at + minutes * 60_000) : null };
}
/** The next moment it is that time of day, up to half a day off either way. */
function momentOf(s: Snapshot, hhmm: string | null): string | null {
  if (!hhmm) return null;
  const now = Date.parse(live.now(s)), day = 86_400_000, [h, m] = hhmm.split(':').map(Number), at = Math.floor(now / day) * day + (h * 60 + m) * 60_000, near = [at - day, at, at + day].sort((a, b) => Math.abs(a - now) - Math.abs(b - now))[0];
  return new Date(near).toISOString();
}

/** All that stands around the form, from what is chosen in it. */
export function aroundForm({ s, fly: f, form, apps, ends, town }: { s: Snapshot; fly: FormFly; form: Form; apps: number | null; ends: Ends; town: (code: string) => string | null }) {
  const { steps } = form, at = steps?.look, held = form.dispatch ? null : form.case?.found, book = held?.booked ? 'done' : !at || at === 'done' ? 'ahead' : at === 'stopped' ? 'turn' : at;
  // Nothing of the flight that is chosen in the form is told of the one that was found.
  const planned = f.kind !== 'free', hhmm = held ? null : f.hhmm, off = held ? null : f.airline && f.row ? f.departureAt : momentOf(s, hhmm), type = held ? null : (f.airline ? f.fleetEntry?.typeName : f.type) || null;
  const line = lineBefore({ s, book, kind: held ? 'airline' : f.kind, online: f.online, scenario: f.scenario, type, hhmm, planMade: held ? held.planned : !!f.plan, apps });
  return {
    // Dots run to the stop only while wayPoint is at it.
    activity: steps?.work ? { kind: 'run' as const, work: true, from: line.start, to: stopAt.book, doneAt: null } : null, steps: steps && steps.steps.length > 0 ? { under: form.steps!.stop, act: 'act.jumpseat', steps: steps.steps, work: steps.work } : null,
    type, line, head: headBefore(form, { callsign: planned && form.to && !held ? f.callsign : '', airline: f.airline ? f.identity?.name ?? null : null, type }), 
    // The last callsign is online still: that this flight is not would say the opposite.
    net: live.stillConnected(s) ? null : netBefore(form.nets),
    picture: pictureOf(line, { callsign: null, meta: '', clock: '', more: { title: '', rows: [] }, from: form.from, to: form.to, free: null }, null), foot: footBefore(form, town, planned),
    ...wayBefore(s, ends, held ? null : form.minutes, off), ...(f.same && { between: null }),
    // What an event is held against: the time that is chosen, and how long the flight takes.
    flight: form.to ? { from: form.from, to: form.to, departs: off, lands: off && form.minutes !== null ? new Date(Date.parse(off) + form.minutes * 60_000).toISOString() : null, online: f.online, left: false, landed: false } satisfies EventsFlight : null,
  };
}
