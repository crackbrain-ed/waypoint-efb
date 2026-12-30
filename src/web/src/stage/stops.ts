// The list of each stop of the line: the plan, what was seen or is expected, how far apart they are, and how far it still is.
import { gateRows, type GateId } from '../flightBand.ts';
import { screenStage } from '../flightScreen.ts';
import { endsOf } from '../flightPage.ts';
import type { Snapshot } from '../state.ts';
import { durationText, formatNumber, formatTime } from '../wire/format.ts';
import { live } from '../wire/select.ts';
import { gatesOf, type LineNode } from './linePlace.ts';
import { planRow, row, runsUntil, simRow, type StageList, type StageRow } from './more.ts';
import { usedRows } from './runway.ts';
import type { Page } from './values.ts';

const WIRE = 'line.stop.more';
const tops = { toc: [live.toTopOfClimb, live.topOfClimbMinutes, 'air.toc'], tod: [live.toTopOfDescent, live.topOfDescentMinutes, 'air.tod'], ld: [live.toGo, live.toGoMinutes, WIRE] } as const;

/** How far it is to a gate in the air, while the aircraft is placed on the route. Where nobody can tell the stage it has no minutes. */
function distance(s: Snapshot, page: Page, id: GateId): StageRow[] {
  if (id !== 'toc' && id !== 'tod' && id !== 'ld') return [];
  const [nmTo, minutesTo, wire] = tops[id], nm = nmTo(s), minutes = screenStage(s) === 'unknown' ? null : minutesTo(s);
  return nm == null ? [] : [simRow(s, page, wire, 'Distance', [`${formatNumber(nm)} NM`, minutes != null && `in ${durationText(minutes * 60000)}`].filter(Boolean).join(', '))];
}

/** A taxi has no time of its own: how long the plan has for it, and how long it took. */
function taxi(s: Snapshot, page: Page, node: LineNode): StageRow[] {
  const times = live.plan(s)?.times, f = live.figures(s), out = node.id === 'taxiOut';
  const [planA, planB, a, b] = out ? [times?.offBlocks, times?.takeOff, f?.offBlocksAt, f?.takeOffAt] : [times?.landing, times?.onBlocks, f?.landedAt, f?.onBlocksAt];
  const lasts = (from: string | null | undefined, to: string | null | undefined) => (from && to && Date.parse(to) >= Date.parse(from) ? durationText(Date.parse(to) - Date.parse(from)) : null);
  const planned = lasts(planA, planB), took = lasts(a, b);
  return [
    row(WIRE, 'Plan', planned ?? (times ? 'not on the plan' : 'no plan')),
    ...(took ? [row(WIRE, 'Actual', took)] : a && !b ? [simRow(s, page, WIRE, 'Until now', durationText(runsUntil(s) - Date.parse(a)))] : node.state === 'done' ? [row(WIRE, 'Actual', 'not seen')] : []),
  ];
}

const stands: Partial<Record<LineNode['state'], string>> = { at: 'here', done: 'done', ahead: 'to come' };
/** The airport is the plan's: which gate it is, or that it is this airport, nobody has read. */
function end(s: Snapshot, node: LineNode): StageRow[] {
  const { from, to } = endsOf(s);
  return [row(WIRE, 'Now', stands[node.state]!), ...planRow(WIRE, 'Airport', node.id === 'gateOut' ? from : to)];
}

export function stopsOf(s: Snapshot, page: Page, nodes: LineNode[], here: number): Record<string, StageList> {
  const gates = gatesOf(s, page.lost, here);
  return Object.fromEntries(nodes.map((n) => {
    const g = gates.find((x) => x.id === n.id);
    const rows = n.id === 'gateOut' || n.id === 'gateIn' ? end(s, n) : !g ? taxi(s, page, n) : [
      ...gateRows(g).map((r) => row(WIRE, r.label, r.at ? formatTime(r.at) : r.words ?? '')),
      ...(g.note === 'passed' ? [row(WIRE, 'Now', 'passed')] : []), ...((g.id === 'to' || g.id === 'ld') && (g.state === 'done' || g.state === 'missed') ? usedRows(s, WIRE, g.id === 'to' ? 'from' : 'to') : []), ...(n.state !== 'ahead' ? [] : distance(s, page, g.id)),
    ];
    return [n.id, { title: n.label, rows }];
  }));
}
