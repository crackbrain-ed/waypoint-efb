// What the pilot opens or is asked around a flight: the entries of "More" with their lists, the words of its two dialogs, and the countdown
// that goes on under one. Pure, like the stages. A product's name comes from the catalogue.
import { askQueue, onStandAsks, type AskItem } from '../asks.ts';
import { awayBar } from '../away.ts';
import { withoutPutAway } from '../flightEnd.ts';
import { screenStage, simAsk } from '../flightScreen.ts';
import type { GateId } from '../flightBand.ts';
import type { PlanAsk, Snapshot, StageId } from '../state.ts';
import { ticketShown } from '../ticket.ts';
import { countdownBanner, hasPlan, isAirline, isOnline, stageRail } from '../viewModel.ts';
import { formatTime } from '../wire/format.ts';
import { say } from '../wire/names.ts';
import { live } from '../wire/select.ts';
import { pressOf } from './emergency.ts';
import { flown, goingMore, type GoingMore } from './going.ts';
import { headOf } from './head.ts';
import { gateOf } from './linePlace.ts';
import type { AppSign, StageList } from './more.ts';
import { realRow, type RealRow } from './realFlight.ts';
import { appRows } from './starting.ts';
import { trackingRow } from './tracking.ts';
import type { Page } from './values.ts';

export interface ListRow { wire: string; label: string; text?: string; tag?: string; app?: AppSign; /** The ask that a press on it brings forward. */ bring?: string }
export interface List { title: string; /** Over the rows. */ why?: string; rows: ListRow[] }
/** The flight that is dropped or ended, by its id. `tonight` is one press, without a question before it. */
export type Ending = { kind: 'cancel' | 'end' | 'tonight'; flight: string };

export interface More {
  /** Whole, as a narrow head may cut it. */
  callsign: string | null;
  route: { from: string; to: string | null } | string | null;
  /** How it is flown, by whom, and the aircraft's registration. */
  facts: StageList['rows'];
  /** The real flight on this route, or why it was not looked up. */
  real: RealRow | null;
  /** The briefs one press away: as figures, or as lines. */
  figures: boolean;
  asks: List | null;
  /** Every app of the flight and its state, in every stage: the stop that has them is not in the picture later. Under them the recorder, also without an app. */
  apps: List;
  /** The asks that wait behind the one in front. */
  count: { n: number; words: string } | null;
  /** Null: not in the air, without a plan, or said already: then it stands behind the sign in the head, but for an emergency, which has that place. */
  going: GoingMore | null;
  record: List | null;
  charts: { flight: string; href: string } | null;
  /** Dispatch runs: the start order is kept in Flows. */
  flows: boolean;
  ending: Ending | null;
  /** The press that switches it on or ends it, while there is one. */
  emergency: ReturnType<typeof pressOf>;
}

const LATER = 'Later';
/** What the pilot changed of it: the ask in front, and the flight whose ask for the sim they put away. */
type Shown = Pick<Page, 'front' | 'later'>;

const AFTER_MS = 5 * 60000;
/** The climb began out of an approach, less than five minutes ago. */
function wentAround(s: Snapshot): boolean {
  const rows = live.stages(s) ?? [], climb = rows.findIndex((r) => r.id === 'climb'), at = rows[climb]?.at;
  return rows[climb - 1]?.id === 'approach' && !!at && Date.parse(live.now(s)) - Date.parse(at) < AFTER_MS;
}
/** Which quiet it is; null where the stage is not known. */
function quietWhy(s: Snapshot, stage: ReturnType<typeof live.stage>): string | null {
  if (live.emergency(s)) return 'Asks wait until the emergency ends.';
  if (live.afterEmergency(s)) return 'Asks wait for 5 minutes after an emergency.';
  if (live.afterRejected(s)) return 'Asks wait for 5 minutes after a rejected take-off.';
  if (!stage) return null;
  if ((stage === 'climb' || stage === 'cruise') && wentAround(s)) return 'Asks wait for 5 minutes after a go-around.';
  return stage === 'prepare' || stage === 'taxiOut' || stage === 'climb' ? 'Asks wait from lining up to 10,000 ft.' : stage === 'cruise' ? 'Asks wait below 3,000 ft.' : 'Asks wait from 10,000 ft until off the runway.';
}

function asks(s: Snapshot, { front, later: putAway }: Shown): Pick<More, 'asks' | 'count'> {
  if (live.interruption(s)) return { asks: null, count: null };
  const queue = askQueue(s, putAway === live.flightId(s) ? null : simAsk(s), front ?? null), bar = awayBar(s), away = bar && (bar.main || bar.others) ? bar : null;
  // Off the network without having chosen it comes before the other asks.
  const first = !!away && (!!live.awayUnasked(s) || !queue.current), behind = first && queue.current ? [queue.current] : [];
  const row = (i: AskItem): ListRow => {
    const label = i.title, wire = 'more.ask', who = i.byWayPoint ? 'by wayPoint' : 'for you';
    if (i.state === 'closed') return { wire, label, text: i.ask?.state === 'seen' ? i.when : [i.ask?.state === 'skipped' ? 'Skipped' : 'Done', i.when].filter(Boolean).join(' ') };
    if (i.state === 'current' && !behind.includes(i)) return { wire, label, text: i.when, tag: 'Now' };
    return { wire, label, text: `${i.state === 'current' ? LATER : i.when}, ${who}`, tag: LATER, ...(!away && !live.raisesNothing(s) && { bring: i.id }) };
  };
  const rows = [
    ...(away ? [{ wire: 'more.ask', label: away.title, text: first ? 'Now, on this page' : 'Later, for you', tag: first ? 'Now' : LATER }] : []),
    ...queue.items.map(row),
  ];
  const later = [...behind, ...queue.later], mine = later.filter((i) => !i.byWayPoint).length + (away && !first ? 1 : 0), why = live.raisesNothing(s) ? quietWhy(s, live.stage(s)) : null;
  const n = mine || later.length;
  return {
    asks: rows.length ? {
      title: 'Asks and steps in this flight', rows,
      ...(why && { why }),
    } : null,
    count: n && !live.emergency(s) ? { n, words: mine ? 'more for you' : 'more by wayPoint' } : null,
  };
}

const causes = { simClosed: 'MSFS stopped', coreRestart: 'wayPoint was closed', flightReplaced: 'the flight changed' };

function askRow(a: PlanAsk): ListRow {
  const at = a.closedAt ? formatTime(a.closedAt) : null, all = (...parts: (string | null | undefined)[]) => parts.filter(Boolean).join(', ');
  const text = a.state === 'skipped' ? all('Skipped', at) : a.state === 'seen' ? all(`Seen by wayPoint: ${a.fact ?? ''}`, at) : a.state === 'done' ? all('Done', at) : 'Waiting';
  return { wire: 'more.record', label: `Ask: ${a.title}`, text };
}

/** The stages in their order: when each began, when those ahead are expected, the asks under their stage, and what was not recorded. */
function record(s: Snapshot): List | null {
  if (!live.flightId(s)) return null;
  const gap = live.interruption(s) ?? null, stage = screenStage(s), current = gap || stage === 'unknown' || stage === 'resume' ? null : stage, plan = !!live.plan(s);
  // Without a plan there is nothing ahead to list after the stand: only what was flown.
  const flownOnly = !plan && !gap && current !== null && current !== 'prepare';
  const ahead: Partial<Record<StageId, GateId>> = plan ? { taxiOut: 'off', climb: 'to', cruise: 'toc', descent: 'tod', taxiIn: 'ld', onStand: 'on' } : {};
  const under = (id: StageId) => (id === 'onStand' || (id === 'prepare' && current === 'prepare') ? live.asks(s) ?? [] : []).filter((a) => onStandAsks.includes(a.id) === (id === 'onStand'));
  const wire = 'more.record', rows = stageRail(s, current).filter((e) => !flownOnly || e.state !== 'upcoming').flatMap((e): ListRow[] => {
    const id = e.state === 'upcoming' ? ahead[e.id] : undefined, g = id && gateOf(s, id), expected = g?.at ? `${g.name}, ${g.kind === 'estimate' ? 'about' : 'plan'} ${formatTime(g.at)}` : null;
    return [
      { wire, label: e.name, text: expected ?? e.fact ?? undefined, tag: e.state === 'current' ? 'Now' : undefined },
      ...(gap?.stageBefore === e.id ? [{ wire, label: 'Not recorded', text: `Since ${formatTime(gap.at)}, ${causes[gap.cause]}`, tag: 'Now' }] : under(e.id).map(askRow)),
    ];
  });
  return {
    title: 'Flight record', rows: flownOnly ? rows : [...rows, { wire, label: 'Debrief' }],
    ...(live.start(s) || live.source(s) === 'replay' ? {} : { why: 'Recorded by itself.' }),
  };
}

/** Of the ways out of a flight only one is there at a time. */
export function endingOf(s: Snapshot): Ending | null {
  const flight = live.flightId(s);
  // The question at its end has the press for it.
  return !flight || live.endQuestion(s) ? null : live.atGate(s) && live.status(s) === 'open' ? { kind: 'tonight', flight } : live.mayCancel(s) ? { kind: 'cancel', flight } : live.status(s) === 'open' ? { kind: 'end', flight } : null;
}
/** The flight that was asked about is the one that is there. */
export const sameFlight = (s: Snapshot, { flight }: Ending): boolean => live.flightId(s) === flight;
/** Its question stays as long as that flight can still be dropped, or is still open. */
export const stillAsked = (s: Snapshot, { kind, flight }: Ending): boolean => live.flightId(s) === flight && (kind === 'cancel' ? !!live.mayCancel(s) : live.status(s) === 'open');

export function moreOf(told: Snapshot, lost: boolean, shown: Shown = {}): More {
  const s = withoutPutAway(told), apps = live.flightId(s) ? appRows(s, lost) : [], head = headOf(s), flight = live.flightId(s), href = live.planCharts(s);
  return {
    callsign: head.callsign, route: head.from ? { from: head.from, to: head.to } : head.free, facts: head.more.rows, real: realRow(s), figures: !!live.figuresBrief(s),
    ...asks(s, shown), apps: { title: 'Apps', rows: [...apps, trackingRow(s, lost)] }, going: lost || (live.goingTo(s) && !live.emergency(s)) ? null : goingMore(s), record: record(flown(s)),
    charts: flight && href && live.chartsButton(s) && live.status(s) !== 'completed' ? { flight, href } : null,
    flows: ticketShown(s) && screenStage(s) !== 'resume', ending: lost ? null : endingOf(s), emergency: pressOf(s, lost),
  };
}

/** One thing that a dialog says of what goes and what stays. */
export interface Limit { icon: string; head?: string; text: string; wire?: string }
export interface Question { title: string; text: string; limits: Limit[]; keep: string; go: string }

export function questionOf(s: Snapshot, { kind }: Ending): Question {
  // This flight's own press alone: of an earlier one nothing changes with this flight.
  const pressed = live.asks(s)?.find((a) => a.openPress?.of === 'flight')?.openPress;
  if (kind === 'cancel') {
    return {
      title: 'Cancel this flight?', text: "wayPoint discards this flight and what it recorded. It won't be in Recent flights.", keep: 'Keep the flight', go: 'Cancel this flight',
      limits: [
        { icon: 'record', head: 'Kept:', text: 'what you chose and typed on Fly.' },
        { icon: 'stopped', head: 'Starting stops:', text: 'no app that still waits is started. What already runs is left alone.' },
        { icon: 'info', head: 'Stays as it is:', text: 'a booking or flight plan already made elsewhere. wayPoint cancels nothing in any other system.' },
        ...(pressed ? [{ icon: 'ticket', text: say(`wayPoint pressed ${pressed.button} for this flight. If {airline} booked it, the booking stays there: wayPoint never cancels one.`) }] : []),
        ...(hasPlan(live.start(s)?.scenario) ? [{ icon: 'route', text: "wayPoint won't use that plan or booking for another flight." }] : []),
      ],
    };
  }
  const parked = !!live.staysOpen(s), scenario = live.start(s)?.scenario;
  // Only what this flight has: without an airline there is no tracker. Of one that began by itself nobody knows whether the client is connected.
  const untouched = isAirline(scenario) ? 'MSFS, {client} and {tracker}. wayPoint presses nothing there: disconnect and end the flight there yourself.'
    : !scenario || isOnline(scenario) ? 'MSFS and {client}. wayPoint presses nothing there: disconnect there yourself.' : 'MSFS. wayPoint presses nothing there.';
  return {
    title: 'End this flight?', text: parked ? 'wayPoint keeps this flight as it ended here, with its landing and debrief.' : "wayPoint stops recording and keeps this flight as incomplete. You can't resume it afterwards.", keep: 'Keep the flight', go: 'End this flight',
    limits: [
      { icon: 'record', head: 'Kept:', text: `track, times and phases since ${formatTime(live.startedAt(s)!)}.`, wire: 'more.kept' },
      ...(parked ? [] : [{ icon: 'minus', head: 'Not there:', text: 'the rest of the flight, and so no score.' }]),
      { icon: 'info', head: 'Stays as it is:', text: say(untouched) },
    ],
  };
}

/** The countdown that runs, with the press that stops it: a dialog has the page behind it out of reach. */
export interface Countdown { text: string; second?: string; label: string; press: 'close.keep' | 'deb.leave' | 'dis.stop'; args: object }
export function countdownOf(s: Snapshot, lost: boolean): Countdown | null {
  let stop: Pick<Countdown, 'press' | 'args'> | null = null;
  const shown = countdownBanner(s, lost, (round) => { stop = { press: 'close.keep', args: { round } }; },
    (flight, round) => { stop = { press: 'deb.leave', args: { flight, round } }; }, (flight, round) => { stop = { press: 'dis.stop', args: { flight, round } }; });
  // The banner's own press only says here which one it is.
  shown?.action?.run();
  return shown?.action && stop ? { text: `${say(shown.title)}${shown.count ?? ''}`, second: shown.body || undefined, label: shown.action.label, ...(stop as Pick<Countdown, 'press' | 'args'>) } : null;
}
