// The band: the whole flight as six gates, the one ahead, and where in the open leg the flight is. Position is time.
// A gate's time is what was seen, an estimate from where the aircraft is, or the plan's, and says which. Pure.
import { screenStage, type ScreenStage } from './flightScreen.ts';
import { delayText } from './plan.ts';
import type { PlanTimes, Snapshot, StageId } from './state.ts';
import { hasPlan, waitingForFlight } from './viewModel.ts';
import { durationText, formatNumber } from './wire/format.ts';

const MINUTE = 60000;

export type GateId = 'off' | 'to' | 'toc' | 'tod' | 'ld' | 'on';
const order: GateId[] = ['off', 'to', 'toc', 'tod', 'ld', 'on'];
const names: Record<GateId, string> = {
  off: 'Off blocks', to: 'Take-off', toc: 'Top of climb', tod: 'Top of descent', ld: 'Landing', on: 'On blocks',
};
const planned: Record<GateId, keyof PlanTimes> = { off: 'offBlocks', to: 'takeOff', toc: 'topOfClimb', tod: 'topOfDescent', ld: 'landing', on: 'onBlocks' };
/** The gate each stage flies towards. */
const ahead: Record<StageId, GateId | null> = {
  prepare: 'off', taxiOut: 'to', climb: 'toc', cruise: 'tod', descent: 'ld', approach: 'ld', taxiIn: 'on', onStand: null,
};

export type TimeKind = 'seen' | 'estimate' | 'plan';
/** How close off blocks is, or how late. The words say it too: the colour only adds to them. */
export type OffBlockTone = 'calm' | 'near' | 'now' | 'late';
/** The owner's minutes: near from 15 before, now from 5 before, late from 1 after. */
export const offBlockMinutes = { near: 15, now: 5, late: 1 } as const;
/** The tone for the time left to off blocks, in ms, from the snapshot's clock (never the browser's). */
export function offBlockTone(left: number): OffBlockTone {
  if (left <= -offBlockMinutes.late * MINUTE) return 'late';
  if (left <= offBlockMinutes.now * MINUTE) return 'now';
  if (left <= offBlockMinutes.near * MINUTE) return 'near';
  return 'calm';
}
/** Under the off-block gate when it has no time. */
export const noOffBlockTime = 'No off-block time on the plan';
export interface Gate {
  id: GateId; name: string;
  /** `missed`: it is behind the flight and nobody saw when, so the flight line has a gap there. */
  state: 'done' | 'missed' | 'next' | 'todo';
  at: string | null; kind: TimeKind | null;
  /** Under the time: "3 min late", "plan", "estimate", "not seen", "no plan". */
  note: string; late: boolean;
  plan: string | null;
  /** The plan beside what happened: "3 min late". */
  difference: string | null;
}
export interface NextGate {
  id: GateId; name: string;
  /** The one countdown of the page: none where the time is not known, or what it rests on is old. */
  when: string | null;
  /** Too wide for the large figure. */
  long: boolean; late: boolean;
  /** In its last minute. */
  soon: boolean;
  at: string | null; kind: TimeKind | null; note: string | null; distance: string | null;
  /** Off blocks only, and only while it counts down: none where the time is not known or what it rests on is old. */
  tone: OffBlockTone | null;
}
export interface Band {
  stage: ScreenStage;
  gates: Gate[];
  next: NextGate | null;
  /** How much of the open leg is behind, 0 to 1; null where its start was not seen or its end is not known. */
  share: number | null;
  /** At the stand: the minutes to off blocks, one tick each. */
  ticks: number | null;
}

/** The stage the flight was in when it stopped, for the band behind a question. */
function legOf(s: Snapshot, stage: ScreenStage): StageId | null {
  if (stage !== 'resume' && stage !== 'unknown') return stage;
  return s.flight?.interruption?.stageBefore ?? s.stage.id;
}

export function flightBand(s: Snapshot, lost: boolean): Band {
  const stage = screenStage(s);
  const leg = legOf(s, stage);
  const flight = s.flight;
  const figures = flight?.figures;
  const times = flight?.plan?.times ?? null;
  const place = flight?.place && !('cantTell' in flight.place) ? flight.place : null;
  const seenAt = (id: StageId) => flight?.stages.find((e) => e.id === id)?.at ?? null;
  const actual: Record<GateId, string | null> = {
    off: figures?.offBlocksAt ?? null, to: figures?.takeOffAt ?? null, toc: seenAt('cruise'), tod: seenAt('descent'),
    ld: figures?.landedAt ?? null, on: figures?.onBlocksAt ?? null,
  };
  const landing = place?.landingAbout ?? null;
  const taxiIn = times?.landing && times.onBlocks ? Date.parse(times.onBlocks) - Date.parse(times.landing) : null;
  const landed = actual.ld ?? landing;
  const estimate: Partial<Record<GateId, string | null>> = {
    toc: place?.tocAbout, tod: place?.todAbout, ld: landing,
    on: landed && taxiIn !== null && taxiIn >= 0 ? new Date(Date.parse(landed) + taxiIn).toISOString() : null,
  };

  const nextId = leg === null ? null : ahead[leg];
  // With the stage unknown only what was seen is behind, and no gate is said to be next.
  const at = leg === null ? Math.max(...order.map((id, i) => (actual[id] ? i + 1 : 0))) : nextId === null ? order.length : order.indexOf(nextId);
  const planless = !hasPlan(flight?.start?.scenario) || !times;
  const inAir = leg !== null && ['climb', 'cruise', 'descent', 'approach', 'taxiIn'].includes(leg);

  const gates = order.map((id, i): Gate => {
    const plan = times?.[planned[id]] ?? null;
    const base = { id, name: names[id], plan };
    if (i < at) {
      const seen = actual[id];
      if (!seen) return { ...base, state: 'missed', at: null, kind: null, note: 'not seen', late: false, difference: null };
      const off = plan === null ? null : Math.round((Date.parse(seen) - Date.parse(plan)) / MINUTE);
      return {
        ...base, state: 'done', at: seen, kind: 'seen', note: off !== null && Math.abs(off) >= 2 ? delayText(seen, plan!) : '',
        late: off !== null && off >= 2, difference: plan === null ? null : delayText(seen, plan),
      };
    }
    // Placed on the route and already past it: the plan's time would count down to something behind the aircraft.
    if (i === at && inAir && place && (id === 'toc' ? place.tocNm === null : id === 'tod' && place.todNm === null) && times?.[planned[id]]) {
      return { ...base, state: 'next', at: null, kind: null, note: 'passed', late: false, difference: null };
    }
    if (inAir && flight?.notHeadingThere) return { ...base, state: i === at ? 'next' : 'todo', at: null, kind: null, note: 'not known', late: false, difference: null };
    // Where the stage is not known no time ahead is worked out.
    const about = inAir && stage === leg ? estimate[id] ?? null : null;
    const time = about ?? plan;
    const kind = about ? 'estimate' as const : plan ? 'plan' as const : null;
    return {
      ...base, state: i === at && nextId ? 'next' : 'todo', at: time, kind, note: kind ?? (planless ? 'no plan' : 'not on the plan'), late: false,
      difference: about && plan ? delayText(about, plan) : null,
    };
  });

  const silent = s.sim.state === 'noData' && !waitingForFlight(s);
  const onStand = leg === 'prepare';
  // The countdown to off blocks runs on wayPoint's clock; every other one rests on the sim's last reading.
  const old = lost || stage === 'resume' || (!onStand && (s.sim.state === 'paused' || s.sim.state === 'off' || silent));
  const gate = nextId === null ? null : gates[at];
  const now = Date.parse(s.now);
  const minutesTo: Partial<Record<GateId, number | null>> = { toc: place?.tocMinutes, tod: place?.todMinutes, ld: place?.toGoMinutes };
  const nm: Partial<Record<GateId, number | null>> = { toc: place?.tocNm, tod: place?.todNm, ld: place?.toGoNm };

  let next: NextGate | null = null;
  let share: number | null = null;
  if (gate) {
    const placed = gate.kind === 'estimate' ? minutesTo[gate.id] ?? null : null;
    const left = placed !== null ? placed * MINUTE : gate.at === null ? null : Date.parse(gate.at) - now;
    const when = old || left === null ? null
      : left <= -MINUTE ? `${durationText(-left)} late` : left < MINUTE ? 'in under 1 min' : `in ${durationText(left)}`;
    const distance = inAir ? nm[gate.id] ?? null : null;
    next = {
      id: gate.id, name: gate.name, when, long: (when?.length ?? 0) > 10, late: left !== null && left <= -MINUTE && !old,
      soon: left !== null && left < MINUTE && left > -MINUTE && !old, at: gate.at, kind: gate.kind,
      note: gate.id === 'off' && gate.at === null ? noOffBlockTime : gate.kind ?? gate.note,
      distance: distance === null ? null : `${formatNumber(distance)} NM`,
      tone: gate.id === 'off' && when !== null && left !== null ? offBlockTone(left) : null,
    };
    const from = at === 0 ? null : gates[at - 1].at;
    if (from !== null && left !== null) {
      const began = Date.parse(from);
      // The dot stands still where the last reading left it.
      const here = old && !onStand ? Date.parse((s.sim.state === 'paused' ? s.sim.since : s.sim.lastSampleAt) ?? s.now) : now;
      const whole = here + left - began;
      share = whole <= 0 ? 1 : Math.min(1, Math.max(0, (here - began) / whole));
    }
  }
  const toGo = onStand && gates[0].at && !lost ? Math.round((Date.parse(gates[0].at) - now) / MINUTE) : null;
  return { stage, gates, next, share: onStand ? 0 : share, ticks: toGo === null || toGo < 1 ? null : Math.min(60, toGo) };
}

/** What a pressed gate says: the plan, what happened or is expected, and the difference. Times only. */
export function gateRows(g: Gate): { label: string; at: string | null; words: string | null }[] {
  const rows: { label: string; at: string | null; words: string | null }[] = [{ label: 'Plan', at: g.plan, words: g.plan ? null : g.note === 'no plan' ? 'no plan' : 'not on the plan' }];
  if (g.state === 'done') rows.push({ label: 'Actual', at: g.at, words: null });
  else if (g.state === 'missed') rows.push({ label: 'Actual', at: null, words: 'not seen' });
  else if (g.kind === 'estimate') rows.push({ label: 'Estimate', at: g.at, words: null });
  else if (g.note === 'not known') rows.push({ label: 'Estimate', at: null, words: g.note });
  if (g.difference) rows.push({ label: 'Difference', at: null, words: g.difference });
  return rows;
}
