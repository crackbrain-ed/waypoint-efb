// What the plan says before the flight: behind the Plan stop and in the list of the stand. Every row is the plan's, and says so.
import { level } from '../openLeg.ts';
import type { Snapshot } from '../state.ts';
import { durationText, formatNumber, formatTime } from '../wire/format.ts';
import { say } from '../wire/names.ts';
import { live } from '../wire/select.ts';
import { planKilos, planRow, row, type StageRow } from './more.ts';

/** How long the plan has it in the air, from the take-off to the landing. Null where the plan does not tell both. */
export function flightTime(s: Snapshot): string | null {
  const { takeOff, landing } = live.plan(s)?.times ?? {}, took = takeOff && landing ? Date.parse(landing) - Date.parse(takeOff) : NaN;
  return took > 0 ? durationText(took) : null;
}

export function planFacts(s: Snapshot): StageRow[] {
  const plan = live.plan(s), aboard = live.planPassengers(s), last = live.planRead(s), status = last?.status, checks = live.checks(s) ?? [], wrong = checks.find((c) => c.state === 'differs');
  if (!plan) return [];
  const { takeoffFuelKg: off, landingFuelKg: left } = plan, first = plan.fixes.find((f) => !['TOC', 'TOD'].includes(f.ident) && (f.minutesFromTakeOff ?? 0) > 0);
  return [
    ...(last?.state === 'failed' ? [row('more.planStatus', 'Read last', `${(last.message ?? say("{planner} can't be read")).replace(/\.$/, '')}.`)] : []),
    ...planRow('more.planRead', 'From your flight plan', `read ${formatTime(plan.pickedAt)}`).map((r) => ({ ...r, source: true as const })),
    ...planRow('more.planRead', 'Weights', plan.converted && 'converted from pounds'),
    ...planRow('more.flightTime', 'Air time', flightTime(s)), ...planRow('more.pax', 'Passengers', aboard == null ? null : formatNumber(aboard)), ...planRow('more.cruise', 'Cruise level', level(plan.initialAltitudeFt)), ...planRow('more.fuel.block', 'Block fuel', planKilos(plan.blockFuelKg)),
    ...planRow('more.fuel.trip', 'Trip fuel', off == null || left == null ? null : `${formatNumber(off - left)} kg`), ...planRow('more.fuel.landing', 'Landing fuel', planKilos(left)),
    ...planRow('more.alternate', 'Alternate', plan.alternate), ...planRow('more.first', 'First waypoint', first?.ident),
    ...planRow('more.checks', 'Checks', checks.length > 0 && [`${checks.filter((c) => c.state === 'matches').length} of ${checks.length} match`, wrong?.note].filter(Boolean).join('. ')),
    ...planRow('more.planStatus', 'Plan', status && status.state !== 'current' && status.line),
  ];
}
