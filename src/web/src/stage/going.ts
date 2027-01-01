// Going back, or landing elsewhere: what is asked in the place of the sentence, and what the page tells once the pilot has said it.
// Then the arrival is the new airport's, and what was planned for the booked one is not told as if it were.
import { screenStage } from '../flightScreen.ts';
import type { GoingTo, PlanTimes, Snapshot } from '../state.ts';
import { formatTime, inAbout } from '../wire/format.ts';
import { live, withPlan } from '../wire/select.ts';
import { firstOf } from './linePlace.ts';
import type { StageDrawing } from './model.ts';
import { row, type StageRow } from './more.ts';
import type { StageSentence } from './sentence.ts';
import { placedNow, type Page } from './values.ts';

const AIR: readonly string[] = ['climb', 'cruise', 'descent', 'approach'];
const flownPlans = new WeakMap<Snapshot, Snapshot>(), bookedOf = new WeakMap<Snapshot, Snapshot>();
/** The snapshot with the plan that was booked. */
export const planned = (s: Snapshot): Snapshot => bookedOf.get(s) ?? s;
/** A top of the line is behind only where it was passed before the pilot said so. */
const passed = (s: Snapshot, id: 'cruise' | 'descent', to: GoingTo): string | null => { const at = firstOf(s, id)?.at; return at && Date.parse(at) <= Date.parse(to.saidAt) ? at : null; };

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
  const made = withPlan(s, { ...rest, to: to.airport, alternate: null, initialAltitudeFt: null, landingFuelKg: null, tripFuelKg: null, times, fixes: to.kind === 'back' ? plan.fixes.slice(0, 1) : [] });
  flownPlans.set(s, made);
  bookedOf.set(made, s);
  return made;
}

/** "XEXB at 10:43Z": what is booked, where the line tells the new airport's. */
const booked = (code: string, at: string | null | undefined): string => (at ? `${code} at ${formatTime(at)}` : code);
/** In the list of the landing and of the stand the plan is the booked airport's, and it says so. */
export function goingStops(s: Snapshot, stops: StageDrawing['stops']): StageDrawing['stops'] {
  const to = live.goingTo(s), times = live.plan(planned(s))?.times;
  if (!to) return stops;
  const at: Record<string, string | null | undefined> = { ld: times?.landing, on: times?.onBlocks };
  return Object.fromEntries(Object.entries(stops).map(([id, list]) => [id, id in at ? { ...list, rows: list.rows.map((r) => (r.label === 'Plan' ? { ...r, text: booked(to.booked, at[id]) } : r)) } : list]));
}

/** Where it goes, and how long until it lands. A go-around and the runway of the approach are nearer than that. */
export function goingSays(s: Snapshot, page: Page, says: (StageSentence | null)[]): (StageSentence | null)[] {
  const to = live.goingTo(s), stage = screenStage(s);
  if (!to || !AIR.includes(stage)) return says;
  const minutes = placedNow(s, page).state === 'ok' ? live.toGoMinutes(s) : null, lands = minutes == null ? [] : [`Landing ${inAbout(minutes)}.`];
  const says0: StageSentence = { tone: 'plain', icon: to.kind === 'back' ? 'return' : 'divert', text: [to.kind === 'back' ? `Back to ${to.airport}.` : `To ${to.airport}.`, ...lands].join(' ') };
  return says.some((x) => x?.icon === 'go-around' || x?.icon === 'stage-approach') ? [...says, says0] : [says0, ...says];
}

export interface GoingQuestion {
  /** Another text for another question. */ key: string; words: string; presses: { press: 'going.yes' | 'going.no'; label: string; args: object }[];
  /** Elsewhere: any airport by its letters, and those it may be with one press. The names stand beside their codes, for who hears them. */
  where?: { args: object; label: string; codes: string[]; names: string[] };
}

const LABELS = { yes: 'Yes', no: 'No' } as const;
/** The question, where nothing else is asked or wrong: every other ask, an emergency, a warning, a controller's call and a time away come before it. */
export function withGoing(s: Snapshot, page: Page, d: StageDrawing): StageDrawing {
  const ask = live.goingAsk(s), flight = live.flightId(s), code = live.planTo(s);
  const free = !page.lost && !live.emergency(s) && live.sim(s) === 'running' && live.slew(s)?.value !== true && !live.away(s) && !d.step && !d.over && !d.buttons.filled && (d.sentence?.tone ?? 'plain') === 'plain';
  if (!ask || !flight || !free) return d;
  const { kind, airport, at, answers } = ask, back = kind === 'back', words = back ? `Going back to ${airport}?` : 'Going to another airport?', args = { flight, airport, at, now: live.now(s) };
  const presses = (back ? answers.filter((a) => a !== 'other') : ['no' as const]).map((answer) => ({ press: `going.${answer}` as const, label: LABELS[answer], args })), airports = ask.airports ?? [];
  const where = back ? undefined : { args, label: ask.allAhead ? 'Airports ahead' : 'Airports around', codes: airports.map((a) => a.icao), names: airports.map((a) => [`Going to ${a.icao}`, a.name].filter(Boolean).join(', ')) };
  return {
    ...d, sentence: { tone: 'plain', icon: back ? 'return' : 'divert', text: words }, going: { key: `${airport} ${at}`, words, presses, where },
    // Until it is answered the way to go, its runway and the estimate are the booked airport's.
    values: d.values.map((v) => (['air.eta', 'air.togo', 'air.run'].includes(v.wire) && v.figure !== null && code ? { ...v, tag: { wire: v.wire, muted: false, ...v.tag, text: [code, v.tag?.text].filter(Boolean).join(', ') } } : v)),
  };
}

/** What the pilot can say of the way without being asked, or what was said and how to take it back. */
export interface GoingMore { flight: string; now: string; title: string; from: string; booked: string; /** Where it goes now, by what the pilot said. */ to: string | null; /** Only then the core takes a press of the way. */ air: boolean; rows: StageRow[] }
export function goingMore(s: Snapshot): GoingMore | null {
  const plan = live.plan(s), flight = live.flightId(s), to = live.goingTo(s), stage = screenStage(s), air = AIR.includes(stage);
  if (!plan || !flight || live.status(s) !== 'open' || live.interruption(s) || stage === 'onStand' || !(to || air)) return null;
  const wire = 'going.said', booking = to?.booked ?? plan.to;
  return {
    flight, now: live.now(s), air, from: plan.from, booked: booking, to: to?.airport ?? null, title: !to ? 'Land at another airport' : to.kind === 'back' ? 'Going back' : `Going to ${to.airport}`,
    rows: to ? [
      row(wire, 'You said it', formatTime(to.saidAt)), ...(to.seenAt ? [to.kind === 'back' ? row(wire, 'wayPoint saw', `the turn at ${formatTime(to.seenAt)}`) : row(wire, 'wayPoint saw it', formatTime(to.seenAt))] : []),
      row(wire, 'Plan', booked(booking, (live.plan(planned(s))?.times ?? plan.times).landing)),
    ] : [],
  };
}
