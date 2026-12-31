// Going back, or landing elsewhere: what is asked in the place of the sentence, and what the page tells once the pilot has said it.
// Then the arrival is the new airport's, and what was planned for the booked one is not told as if it were.
import { screenStage } from '../flightScreen.ts';
import type { GateId } from '../flightBand.ts';
import type { GoingTo, PlanTimes, Snapshot } from '../state.ts';
import { formatTime, inAbout } from '../wire/format.ts';
import { live, withPlan } from '../wire/select.ts';
import { gateAt, type LineModel, type Place } from './linePlace.ts';
import type { StageDrawing } from './model.ts';
import { planRow, row, type StageRow } from './more.ts';
import type { StageSentence } from './sentence.ts';
import { placedNow, type Page } from './values.ts';

const flownPlans = new WeakMap<Snapshot, Snapshot>(), bookedOf = new WeakMap<Snapshot, PlanTimes>();
/** A top of the line is behind only where it was passed before the pilot said so. */
const passed = (s: Snapshot, id: 'cruise' | 'descent', to: GoingTo): string | null => { const at = live.stages(s)?.find((e) => e.id === id)?.at; return at && Date.parse(at) <= Date.parse(to.saidAt) ? at : null; };

/** The snapshot with the plan as it is flown: to the airport the pilot said, with nothing in it that was planned for the booked one. */
export function flown(s: Snapshot): Snapshot {
  const to = live.goingTo(s), plan = live.plan(s);
  if (!to || !plan || plan.to === to.airport) return s;
  const kept = flownPlans.get(s);
  if (kept) return kept;
  const { offBlocks, takeOff, topOfClimb, topOfDescent } = plan.times;
  const times: PlanTimes = { ...plan.times, offBlocks, takeOff, topOfClimb: passed(s, 'cruise', to) && topOfClimb, topOfDescent: passed(s, 'descent', to) && topOfDescent, landing: null, onBlocks: null };
  const { destinationRunway: _, ...rest } = plan;
  // The departure's place stays: going back it is the arrival's too.
  const made = withPlan(s, { ...rest, to: to.airport, alternate: null, initialAltitudeFt: null, landingFuelKg: null, times, fixes: to.kind === 'back' ? plan.fixes.slice(0, 1) : [] });
  flownPlans.set(s, made);
  bookedOf.set(made, plan.times);
  return made;
}

/** The last thing behind the aircraft that stays on the line, and when it was. */
function behind(s: Snapshot, to: GoingTo): [GateId, string | null | undefined] {
  const [down, level] = [passed(s, 'descent', to), passed(s, 'cruise', to)];
  return down ? ['tod', down] : level ? ['toc', level] : ['to', live.takeOffAt(s) ?? live.stages(s)?.[0]?.at];
}

/** Between what is behind and the landing, by the time flown and the time left. Null where the flight goes as booked. */
export function goingPlace(s: Snapshot, page: Page): Place | null {
  const to = live.goingTo(s);
  if (!to) return null;
  const [gate, since] = behind(s, to), left = live.toGoMinutes(s), from = gateAt[gate], last = page.last && page.last.flight === live.flightId(s) ? page.last.at : null;
  const been = Math.max(0, Date.parse(live.simReadAt(s) ?? live.now(s)) - Date.parse(since ?? to.saidAt));
  if (left == null) return { at: Math.min(gateAt.ld, Math.max(from, last ?? from)), placed: false };
  const whole = been + left * 60000;
  return { at: from + (whole > 0 ? been / whole : 1) * (gateAt.ld - from), placed: true };
}

/** The line to the new airport: up, and down to its landing. A top that was not reached before is not on it. */
export function goingLine(s: Snapshot, line: LineModel): LineModel {
  const to = live.goingTo(s);
  if (!to) return line;
  const gone: string[] = [...(passed(s, 'cruise', to) ? [] : ['toc']), ...(passed(s, 'descent', to) ? [] : ['tod'])], first = gone.length === 2 ? gateAt.off - 0.4 : gone.length ? 4.4 : 8.7;
  return { ...line, nodes: line.nodes.filter((n) => !gone.includes(n.id)), heights: [[gateAt.off, 0], [gateAt.to, 0], [gateAt.toc, 1], [gateAt.tod, 1], [gateAt.ld, 0], [gateAt.on, 0]], ...(line.aircraft.at < gateAt.ld && { camera: { ...line.camera, from: first, to: 16.5 } }) };
}

/** "XEXB at 10:43Z": what is booked, where the line tells the new airport's. */
const booked = (code: string, at: string | null | undefined): string => (at ? `${code} at ${formatTime(at)}` : code);
/** In the list of the landing and of the stand the plan is the booked airport's, and it says so. */
export function goingStops(s: Snapshot, stops: StageDrawing['stops']): StageDrawing['stops'] {
  const to = live.goingTo(s), times = bookedOf.get(s);
  if (!to) return stops;
  const at: Record<string, string | null | undefined> = { ld: times?.landing, on: times?.onBlocks };
  return Object.fromEntries(Object.entries(stops).map(([id, list]) => [id, id in at ? { ...list, rows: list.rows.map((r) => (r.label === 'Plan' ? { ...r, text: booked(to.booked, at[id]) } : r)) } : list]));
}

/** Where it goes, and how long until it lands. A go-around and the runway of the approach are nearer than that. */
export function goingSays(s: Snapshot, page: Page, says: (StageSentence | null)[]): (StageSentence | null)[] {
  const to = live.goingTo(s), stage = screenStage(s);
  if (!to || !['climb', 'cruise', 'descent', 'approach'].includes(stage)) return says;
  const minutes = placedNow(s, page).state === 'ok' ? live.toGoMinutes(s) : null, lands = minutes == null ? [] : [`Landing ${inAbout(minutes)}.`];
  const says0: StageSentence = { tone: 'plain', icon: to.kind === 'back' ? 'return' : 'divert', text: [to.kind === 'back' ? `Back to ${to.airport}.` : `To ${to.airport}.`, ...lands].join(' ') };
  return says.some((x) => x?.icon === 'go-around' || x?.icon === 'stage-approach') ? [...says, says0] : [says0, ...says];
}

export interface GoingQuestion { /** Another text for another question. */ key: string; words: string; presses: { press: 'going.yes' | 'going.no' | 'going.other'; label: string; args: object }[] }

const LABELS = { yes: 'Yes', other: 'Other airport', no: 'No' } as const;
/** The question, where nothing else is asked or wrong: every other ask, a warning, a controller's call and a time away come before it. */
export function withGoing(s: Snapshot, page: Page, d: StageDrawing): StageDrawing {
  const ask = live.goingAsk(s), flight = live.flightId(s), code = live.planTo(s);
  const free = !page.lost && live.sim(s) === 'running' && live.slew(s)?.value !== true && !live.away(s) && !d.step && !d.over && !d.calls && !d.buttons.filled && (d.sentence?.tone ?? 'plain') === 'plain';
  if (!ask || !flight || !free) return d;
  const { kind, airport, at, answers } = ask, back = kind === 'back', words = back ? `Going back to ${airport}?` : `Going to ${airport} instead?`;
  const presses = answers.map((answer) => ({ press: `going.${answer}` as const, label: LABELS[answer], args: { flight, airport, at, now: live.now(s) } }));
  return {
    ...d, sentence: { tone: 'plain', icon: back ? 'return' : 'divert', text: words }, going: { key: `${airport} ${at}`, words, presses },
    // Until it is answered the estimate is the booked airport's.
    values: d.values.map((v) => (v.wire === 'air.eta' && v.figure !== null && code ? { ...v, tag: { wire: v.wire, text: code, muted: false } } : v)),
  };
}

/** Over the foot, where the airport is another one now: what is booked. */
export const goingNote = (s: Snapshot): string | null => { const to = live.goingTo(s); return to && !live.staysOpen(s) ? `Booked: ${booked(to.booked, bookedOf.get(s)?.landing)}` : null; };

/** In "More": what the pilot can say of the way without being asked, or what was said and how to take it back. */
export interface GoingMore { flight: string; now: string; title: string; from: string; booked: string; /** Where it goes now, by what the pilot said. */ to: string | null; rows: StageRow[] }
export function goingMore(s: Snapshot, lost: boolean): GoingMore | null {
  const plan = live.plan(s), flight = live.flightId(s), to = live.goingTo(s);
  if (!plan || !flight || lost || live.status(s) !== 'open' || live.interruption(s) || !['climb', 'cruise', 'descent', 'approach'].includes(screenStage(s))) return null;
  const wire = 'going.said', booking = to?.booked ?? plan.to;
  return {
    flight, now: live.now(s), from: plan.from, booked: booking, to: to?.airport ?? null, title: !to ? 'Land at another airport' : to.kind === 'back' ? `Going back to ${to.airport}` : `Going to ${to.airport}`,
    rows: to ? [
      ...(to.name ? [row(wire, 'Airport', to.name)] : []), row(wire, 'You said it', formatTime(to.saidAt)), ...(to.seenAt ? [row(wire, 'wayPoint saw it', formatTime(to.seenAt))] : []),
      ...planRow(wire, 'Booked', booked(booking, live.plan(s)?.times.landing)),
    ] : [],
  };
}
