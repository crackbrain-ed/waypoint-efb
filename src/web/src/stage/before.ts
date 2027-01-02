// The stops before the flight, from the booking to the connection: where they stand on the line, how each stands, and the facts behind it.
import { askQueue } from '../asks.ts';
import { overFlight } from '../planScreen.ts';
import type { FlightValue, PlanAsk, Snapshot } from '../state.ts';
import { ticketView } from '../ticket.ts';
import { formatTime } from '../wire/format.ts';
import { calledFor, say } from '../wire/names.ts';
import { live } from '../wire/select.ts';
import { isAirline } from '../viewModel.ts';
import type { StageButton } from './buttons.ts';
import { nameFor, pluginOff, readPress } from './asks.ts';
import type { LineNode, StopId } from './linePlace.ts';
import { roleOf } from '../tools.ts';
import { from, planRow, row, type StageList, type StageRow } from './more.ts';
import { planFacts } from './planFacts.ts';
import { appRows, asRead, startFailed, trackerAt } from './starting.ts';
import { renamed, stepOf, stepsOf, type StageStep } from './step.ts';
import type { Page } from './values.ts';
import { ofpOf } from './ways.ts';
import { workedFor } from './working.ts';

export const stopAt: Record<StopId, number> = { book: -10, plan: -8, file: -6, start: -4, connect: -2 };
const drawn: Record<StopId, { icon: string; label: string }> = {
  book: { icon: 'ticket', label: 'Book' }, plan: { icon: 'route-plane', label: 'Plan' }, file: { icon: 'globe', label: 'File' }, start: { icon: 'power', label: 'Launch' }, connect: { icon: 'headset', label: 'Connect' },
};
/** So far before its first stop the line begins, and the aircraft stands there. */
const AHEAD = { book: 1.4, plan: 2, file: 2, start: 2, connect: 2 };

export interface Before { nodes: LineNode[]; start: number; stops: Record<string, StageList> }

const stands: Record<LineNode['state'], string> = { done: 'done', ahead: 'to come', at: 'here', working: 'at work', turn: 'your turn', failed: 'failed', skipped: 'skipped' };
/** The step that is asked or at work says how its stop stands. Of the others the flight does. */
function stateOf(s: Snapshot, id: StopId, state: ReturnType<typeof stepsOf>[number]['state'], step: StageStep | null): LineNode['state'] {
  if (step?.stop === id && step.look !== 'next') return step.look === 'work' ? 'working' : step.look === 'stopped' ? 'turn' : step.look;
  // Something else is asked first: what didn't start is seen all the same.
  if (id === 'start' && startFailed(s)) return 'failed';
  // Connecting waits for the answer about the plan: one thing at a time is asked.
  if (id === 'connect' && step?.key === 'planGone' && state !== 'done') return live.asks(s)?.some((a) => a.id === 'connect' && a.state === 'skipped') ? 'skipped' : 'ahead';
  return ({ done: 'done', off: 'skipped', working: 'working', needs: 'turn', waiting: 'ahead' } as const)[state];
}
/** wayPoint saw its result and did not make it. Of the apps each has its own word. */
const byHand = (s: Snapshot, id: StopId): boolean => id !== 'start' && !!live.steps(s)?.some((x) => x.step === id && x.state === 'doneByHand');
/** Its last line: who does it, and what became of it where the name does not say. One with a state to tell has the word of the state. */
function noteOf(s: Snapshot, id: StopId, state: LineNode['state'], step: StageStep | null): string | null {
  const mine = step?.stop === id ? step : null, of = { book: 'airline', plan: 'planner', file: 'network', connect: 'client' } as const;
  // The rows under it say how each app stands.
  if (id === 'start') return mine?.look === 'stopped' ? 'stopped' : null;
  if (mine?.stand) return mine.stand;
  if (mine?.look === 'stopped') return 'stopped';
  if (pluginOff(s, id) && state !== 'done') return 'plugin off';
  if (state === 'turn' || state === 'failed' || state === 'skipped') return null;
  if (state === 'done' && byHand(s, id)) return 'you did it';
  return nameFor(of[id]);
}

const sides = (text: string, label: string): StageRow => row('dis.over', renamed(label), text);
/** What differs, side by side, behind the stop it is about. */
function over(s: Snapshot, id: StopId): StageRow[] {
  const differs = overFlight(s), checks = live.checks(s), at = (check: string) => checks?.some((c) => c.id === check && c.state === 'differs');
  const stop: StopId = at('tonights') || at('atOrigin') ? 'plan' : 'file', asked = (live.asks(s) ?? []).find((a) => a.differs && (a.state === 'current' || a.state === 'waiting'));
  const its: Partial<Record<PlanAsk['id'], StopId>> = { makePlan: 'book', submitFiling: 'file' }, both = asked?.differs;
  return [
    ...(differs && (id === stop || id === 'plan') ? differs.sides.map((x) => sides(x.code, x.label)) : []),
    ...(both && its[asked.id] === id ? [both.here, both.there].map((x) => sides(x.value ?? 'not there', x.name)) : []),
  ];
}

const text = (v: { value: string | null } | null | undefined): string | null => (v?.value ? String(v.value) : null);
const isTime = (v: string) => /^\d{4}-\d\d-\d\dT/.test(v);
/** Off blocks as the plan has it, as on the line; before the plan as the flight was given it, "about" while nobody chose it and it is not booked. `given`: that one, where the plan has another. */
export function offBlocks(s: Snapshot): { at: string; plan: boolean; given: string | null } | null {
  const own = text(live.departureTime(s)), given = own && isTime(own) ? formatTime(own) : own, planned = live.planOffBlocks(s), at = planned ? formatTime(planned) : null;
  return at ? { at, plan: true, given: given === at ? null : given } : given ? { at: live.departureTime(s)?.source === 'soonest' ? `about ${given}` : given, plan: false, given: null } : null;
}
const sources: Record<NonNullable<FlightValue['source']>, string> = { plan: 'the plan from {planner}', booking: 'your booking in {airline}', sim: 'the sim', pilot: 'your choice on Fly', soonest: 'company time' };
/** Who named a value that Dispatch passes on; null while nobody is known to have. */
export const sourceOf = (v: FlightValue | null | undefined): string | null => (v?.source ? say(sources[v.source]) : null);
/** The same as rows of its list. */
export const passedOn = (source: string | null): StageRow[] => (source ? [from(source.replace(/^./, (c) => c.toUpperCase()), null)] : []);
export const typeOf = (s: Snapshot): string | null => text(live.aircraftType(s)) ?? live.planType(s) ?? null;
/** The aircraft's profile at the planner, as it stands before the plan is there. */
const profileOf = (s: Snapshot) => ticketView(s, askQueue(s, null), null).open.values.find((v) => v.key === 'profile')?.value?.[0].text;
const some = (wire: string, label: string, said: string | null | undefined): StageRow[] => (said ? [row(wire, label, said)] : []);

/** The row of a stop that says how its step ends. */
export const ENDS = 'How it ends';
/** Where an airline's flight goes from and to, and who says so. While a jumpseat is asked for, the pilot is not where the flight starts. */
function ends(s: Snapshot): StageRow[] {
  const { from: a, to: b, scenario } = live.start(s) ?? {}, wire = 'dis.facts', away = live.asks(s)?.some((x) => x.id === 'jumpseat' && (x.state === 'current' || x.state === 'waiting'));
  if (!isAirline(scenario) || live.plan(s)) return [];
  return [...some(wire, 'From', away || !a ? null : `${a}, where ${live.listsAirline(s)?.name ?? 'your airline'} has you`), ...some(wire, 'To', b && `${b}, from the flight you chose`)];
}

function factsOf(s: Snapshot, id: StopId, lost: boolean, step: StageStep | null): StageRow[] {
  const plan = live.plan(s), filing = live.filing(s), run = live.starting(s), callsign = text(live.callsign(s)) ?? live.planCallsign(s), wire = 'dis.facts', off = offBlocks(s), reg = text(live.registration(s));
  const flight = [...some(wire, 'Callsign', callsign), ...(off ? off.plan ? planRow('dis.dep', 'Off blocks', off.at) : [row('dis.dep', 'Off blocks', off.at)] : []), ...some(wire, 'Aircraft', [reg, typeOf(s)].filter(Boolean).join(', '))];
  switch (id) {
    case 'book': return [...ends(s), ...flight];
    case 'plan': return plan ? planFacts(s) : [...flight, ...some(wire, 'Profile', profileOf(s))];
    case 'file': {
      const points = plan?.fixes.filter((f) => f.ident !== 'TOC' && f.ident !== 'TOD') ?? [], sent = (live.askActivity(s) ?? []).find((a) => a.ask === 'submitFiling' && a.at === 'pressed'), waited = workedFor(sent?.since, live.now(s));
      return [
        ...some('dis.filing', 'Flight plan', filing?.state === 'seen' ? say(filing.filedAt ? `{network} has it, filed ${formatTime(filing.filedAt)}` : '{network} has it') : sent ? (waited ? `Sent, looked for since ${waited}` : 'Sent') : null),
        ...some(wire, 'Callsign', callsign), ...(points.length ? planRow(wire, 'Route', points.length > 1 ? `${points[0].ident} to ${points.at(-1)!.ident}` : points[0].ident) : []),
        ...some(wire, 'Against the plan', filing?.same ? 'The same' : filing?.differences.length ? 'Differs' : null),
      ];
    }
    case 'start': return [...(run && run.of > 0 ? [row(wire, 'Running', asRead(s, lost, `${run.up} of ${run.of}`))] : []), ...appRows(s, lost, trackerAt(s, step ? [step, ...(step.also ?? [])] : [])), ...some('dis.trackerIdle', calledFor('tracker').replace(/^./, (c) => c.toUpperCase()), live.trackerIdle(s))];
    case 'connect': {
      const { callsign: as, type } = live.connect(s) ?? {}, count = live.askCountdown(s);
      return [...some('dis.conn', 'Callsign', as ?? callsign), ...some(wire, 'Type', type), ...(count ? [row('dis.conn', 'In', `${count.secondsLeft} s`)] : [])];
    }
  }
}

/** The plan can be read once more where the core takes that press: a flight before it moves, with nothing read just now. */
const again = (s: Snapshot, page: Page): StageButton[] => (live.planReadAt(s) === 'checking' || !live.plan(s) ? [] : [readPress({ flight: live.flightId(s)!, lost: page.lost })]);

/**
 * The same where the Plan stop is out of the picture: at the stand, and while it connects. It is there until the
 * aircraft leaves the stand, and stays, not to be pressed, while the plan is being read.
 */
export const readAgain = (s: Snapshot, page: Page): Partial<StageList> => {
  const before = live.stage(s) === null || live.stage(s) === 'prepare';
  const ofp = ofpOf(s);
  if (!live.plan(s) || !live.start(s) || !before || live.status(s) !== 'open' || live.interruption(s)) return {};
  return { presses: [readPress({ flight: live.flightId(s)!, lost: page.lost || live.planReadAt(s) === 'checking' })], ...(ofp && { ofp }) };
};

export function beforeOf(s: Snapshot, page: Page, step: StageStep | null = stepOf(s, page)): Before | null {
  const told = stepsOf(s);
  if (!told.length) return null;
  // A way of flying the page does not know has fewer stops than its flight asks about: the stop of the step that is there stands with them.
  const now = step?.stop, all = now && !told.some((x) => x.stop === now) ? [...told, { stop: now, state: 'waiting' as const }].sort((a, b) => stopAt[a.stop] - stopAt[b.stop]) : told, [first] = all;
  const nodes = all.map(({ stop: id, state }): LineNode => {
    const now = stateOf(s, id, state, step), off = now !== 'done' && now !== 'skipped' && !!pluginOff(s, id);
    return { id, at: stopAt[id], ...drawn[id], note: noteOf(s, id, now, step), time: null, state: now, above: false, ...(off && { yours: true }) };
  });
  const stops = Object.fromEntries(nodes.map((n): [string, StageList] => {
    const id = n.id as StopId, ends = [step, ...(step?.also ?? [])].find((x) => x?.stop === id && x.sentence?.ends)?.sentence?.second, stopped = step?.stop === id && step.look === 'stopped';
    return [id, { title: n.label, rows: [row('dis.state', 'State', [step?.stop === id && step.stand ? step.stand : stopped ? 'stopped' : id === 'connect' && n.yours && n.state === 'ahead' ? null : stands[n.state], n.yours && 'plugin off'].filter(Boolean).join(', ')), ...some('dis.state', ENDS, ends), ...over(s, id), ...factsOf(s, id, page.lost, step)], ...(id === 'plan' && live.plan(s) && { presses: again(s, page), charts: true, ...(ofpOf(s) && { ofp: ofpOf(s)! }) }) }];
  }));
  return { nodes, start: stopAt[first.stop] - AHEAD[first.stop], stops };
}
