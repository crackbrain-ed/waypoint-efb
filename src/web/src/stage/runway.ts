// The runway in use at either end, where it is known from, and the wind against it. The directions are rough: a runway's number is magnetic,
// the wind of a report is true.
import { runwayDeg, runwayOf, type RunwayInUse } from '../openLeg.ts';
import { screenStage } from '../flightScreen.ts';
import type { AirportWeather, Snapshot } from '../state.ts';
import { alongKt, approachWords, noseWords } from '../weatherWords.ts';
import { formatAge } from '../wire/format.ts';
import { say } from '../wire/names.ts';
import { live } from '../wire/select.ts';
import { ofPlan, planRow, row, type StageRow } from './more.ts';
import { reading, type Page, type StageValue } from './values.ts';
import { isOld } from './weather.ts';

export type End = 'from' | 'to';
export interface WindOf { fromDeg: number; kt: number; surface: boolean }
const airport = (s: Snapshot, end: End) => (end === 'from' ? live.networkFrom(s) : live.networkTo(s)) ?? null;
const ofPlanAt = (s: Snapshot, end: End): string | null => (end === 'from' ? live.planRunwayFrom(s) : live.planRunwayTo(s)) ?? null;

/** The runway the aircraft was read on: lined up or in the roll, then that of the take-off or the landing. `plan`: the plan's, where it has another one there. `planned`: it is at the airport of the plan. */
export function usedAt(s: Snapshot, end: End): { runway: string; plan: string | null; planned: boolean } | null {
  const out = end === 'from', f = live.figures(s), at = out ? f?.takeOffAt : f?.landedAt, now = live.airportPlace(s), part = live.ground(s)?.part, plan = ofPlanAt(s, end), airport = out ? live.planFrom(s) : live.planTo(s);
  const read = at ? live.keptPlaces(s)?.find((k) => k.at === at && k.stage === (out ? 'climb' : 'taxiIn')) : out && now?.kind === 'runway' && (part === 'linedUp' || part === 'takeOffRoll') ? now : null;
  const runway = read?.name?.replace(/^Runway /, ''), planned = !airport || read?.airport === airport;
  return runway ? { runway, plan: planned && plan !== runway ? plan : null, planned } : null;
}
/** The runway used of a gate that is behind, with the plan's beside it only where that is another one or nothing was read. A flight that kept no place at all says nothing of it: its landing runway may stand in its debrief. */
export function usedRows(s: Snapshot, wire: string, end: End): StageRow[] {
  const used = usedAt(s, end);
  return !live.keptPlaces(s) ? [] : [row(wire, 'Runway', used?.runway ?? 'not known'), ...(used ? planRow(wire, 'Runway', used.plan) : planRow(wire, 'Runway', ofPlanAt(s, end)))];
}
/** Said in the first climb and in the taxi in, and only of a runway that is not the plan's. A fact, in the words of no fault. */
export function anotherRunway(s: Snapshot, end: End): string | null {
  const plan = usedAt(s, end)?.plan, stage = screenStage(s);
  if (!plan || (end === 'from' ? stage !== 'climb' || live.stages(s)?.some((e) => e.id === 'cruise' || e.id === 'approach') : stage !== 'taxiIn')) return null;
  const { runway } = usedAt(s, end)!;
  return end === 'from' ? `Took off from ${runway}. The plan says ${plan}.` : `Landed on ${runway}. The plan says ${plan}.`;
}

export function inUse(s: Snapshot, end: End): RunwayInUse {
  const used = usedAt(s, end);
  return used?.planned ? { runway: used.runway, from: 'used', note: '' } : runwayOf(airport(s, end), end === 'from', ofPlanAt(s, end));
}
/** An old report has its mark in the foot alone, so nothing else is told from it. */
export const reportAt = (s: Snapshot, end: End): AirportWeather['report'] => { const w = end === 'from' ? live.weatherFrom(s) : live.weatherTo(s); return w && !isOld(w, live.now(s)) ? w.report : null; };

/** The report's wind at the airport; without one the sim's at the aircraft, while it is read now. One from changing directions has none. */
export function windAt(s: Snapshot, page: Page, end: End): WindOf | null {
  const r = reportAt(s, end);
  if (r && r.windKt !== null) return r.windFromDeg === null ? null : { fromDeg: r.windFromDeg, kt: r.windKt, surface: true };
  const from = reading(live.windFrom(s), page), kt = reading(live.windSpeed(s), page);
  return from && kt && from.good.state === 'ok' && kt.good.state === 'ok' ? { fromDeg: from.n, kt: kt.n, surface: false } : null;
}

/** "3 kt from the right": the part across the runway. Where that is nothing, the part along it. */
export function againstRunway({ fromDeg, kt }: WindOf, heading: number): string | null {
  const across = Math.round(kt * Math.sin(((fromDeg - heading) * Math.PI) / 180));
  if (across) return `${Math.abs(across)} kt from the ${across > 0 ? 'right' : 'left'}`;
  return Math.round(kt) ? noseWords(fromDeg, kt, heading) : null;
}

/** The facts behind a runway: who names it, the approach, and both parts of the wind against it. */
export function runwayRows(s: Snapshot, page: Page, end: End): StageRow[] {
  const { runway, from, note } = inUse(s, end), w = windAt(s, page, end), heading = runwayDeg(runway), report = reportAt(s, end);
  const approach = end === 'to' && from === 'atis' && report ? approachWords(report) : null, { readAt, letter } = airport(s, end)?.atis ?? {};
  const against = w && heading !== null ? [...new Set([Math.round(alongKt(w.fromDeg, w.kt, heading)) ? noseWords(w.fromDeg, w.kt, heading) : null, againstRunway(w, heading)])].filter(Boolean).join(', ') : null;
  return [
    ...(note ? [{ wire: 'more.rwy.note', label: 'ATIS', text: from !== 'atis' ? note : letter ? `Letter ${letter}` : 'It names the runway' }] : []),
    ...(approach ? [{ wire: 'more.rwy.note', label: 'Approach', text: approach }] : []),
    ...(against ? [{ wire: 'more.wind.nose', label: w!.surface ? 'Wind on the runway' : 'Wind here on the runway', text: against }] : []),
    ...(from === 'plan' ? ofPlan(s).map((r) => ({ ...r, label: 'Runway read from', tag: 'plan' as const })) : []),
    ...(from === 'atis' ? [{ wire: 'more.source', label: 'Runway read from', text: `${say('{network}')}${readAt ? `, ${formatAge(readAt, live.now(s))}` : ''}` }] : []),
    ...(runway && from === 'plan' ? [{ wire: 'more.method', label: 'How the runway is read', text: "The plan's runway: no ATIS says which is in use." }] : []),
  ];
}

/** The runway in the list of a stage, where no value of its own shows it. */
export function runwayAside(s: Snapshot, page: Page, end: End): StageRow[] {
  const { runway, from, note } = inUse(s, end);
  const wire = end === 'from' ? 'std.rwy' : 'air.run';
  return runway ? [...(from === 'plan' ? planRow(wire, 'Runway', runway) : [row(wire, 'Runway', runway)]), ...runwayRows(s, page, end)] : note ? [row('more.why', 'Runway, not known', `${note}.`)] : [];
}

/** The tag of a runway that only the plan names. */
export const planTag = (from: RunwayInUse['from'], wire: string): StageValue['tag'] => (from === 'plan' ? { wire, text: 'plan', muted: false } : undefined);

/** The runway in use with the wind against it. */
export function runway(s: Snapshot, page: Page, end: End = 'from'): StageValue | null {
  const wire = end === 'from' ? 'std.rwy' : 'air.run', { runway: name, from } = inUse(s, end), w = windAt(s, page, end), heading = runwayDeg(name), against = w && heading !== null ? againstRunway(w, heading) : null;
  const tag = planTag(from, wire), plan = from === 'used' ? usedAt(s, end)!.plan : null;
  return name === null ? null : { wire, label: 'Runway', figure: name, code: true, ...(plan && { under: { wire, text: `plan ${plan}` } }), ...(against && { unit: /wind/.test(against) ? against : `wind ${against}` }), ...(tag && { tag }), state: 'ok', more: { title: 'Runway', rows: runwayRows(s, page, end) } };
}
