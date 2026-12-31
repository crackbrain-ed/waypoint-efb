// An emergency: the nearest airport with what is known of it, and that nothing is sent. Nothing is asked in it. No airport is called suitable.
import type { Snapshot } from '../state.ts';
import { formatAge, formatNumber, formatTime } from '../wire/format.ts';
import { say } from '../wire/names.ts';
import { live } from '../wire/select.ts';
import type { StageButton } from './buttons.ts';
import type { StageAsk } from './dispatch.ts';
import { callOf } from './atc.ts';
import { awayOf, canAnswer } from './away.ts';
import { question } from './drawing.ts';
import { dropped } from './dropped.ts';
import { goingMore, type GoingMore } from './going.ts';
import { headOf } from './head.ts';
import { gateAt, TAXI_OUT, type LineModel } from './linePlace.ts';
import type { StageDrawing } from './model.ts';
import { row, type StageList } from './more.ts';
import { pictureOf } from './picture.ts';
import { planSource } from './planPart.ts';
import { netOf } from './net.ts';
import { notAnswering, type StageSentence } from './sentence.ts';
import type { Good, Page, StageValue } from './values.ts';

type Near = NonNullable<ReturnType<typeof live.emergency>>['nearest'][number];
export const NOTHING_SENT = 'Nothing is sent, closed or disconnected.';
const NEAREST = 'Nearest airport', LARGER = 'Nearest larger airport', HERE = 7.3;
const none = {
  noPlace: { sign: 'Not known', why: "wayPoint doesn't know where the aircraft is." }, noList: { sign: 'Not known', why: 'wayPoint has no list of airports.' },
  noneNear: { sign: 'None within 500 NM', why: undefined },
} as const;

const miles = (nm: number): string => (nm < 1 ? 'under 1 NM' : `${formatNumber(Math.round(nm))} NM`);
/** Those that lead, one after another: the small ones stand in the list alone, and only with no other near does the nearest of them lead. */
const leading = (all: Near[]): Near[] => { const larger = all.filter((a) => !a.small); return larger.length ? larger : all.slice(0, 1); };
/** With a small one nearer, the first that leads is not the nearest. */
const nearestLabel = (all: Near[]): string => (all[0] === leading(all)[0] ? NEAREST : LARGER);
/** Where a small one is near, one that is not told may lie between two that lead. */
const nextLabel = (all: Near[], { icao }: Near, first: Near): string => (icao !== first.icao ? (all.some((a) => a.small) ? `Next, ${icao}` : `Next nearest, ${icao}`)
  : first === all[0] ? `Nearest, ${icao}` : `Nearest larger, ${icao}`);
const metres = (ft: number): string => `${formatNumber(Math.round((ft * 0.3048) / 10) * 10)} m`;
const runwayText = ({ runway, lengthFt }: Near): string => (runway && lengthFt ? `runway ${runway}, ${metres(lengthFt)}` : 'runway length not known');

function windOf({ wind }: Near, s: Snapshot, good: Good): StageValue {
  const at = { wire: 'emg.wind', label: 'Wind' } as const;
  if (!wind) return { ...at, figure: null, state: 'sign', sign: 'not known', more: { title: at.label, rows: [row(at.wire, 'Report', "wayPoint has no report with a time for this airport.")] } };
  const from = wind.fromDeg === null ? 'variable' : `from ${String(wind.fromDeg).padStart(3, '0')}°`, gusts = wind.gustKt ? `gusts ${formatNumber(wind.gustKt)}, ` : '';
  return {
    ...at, ...(wind.kt ? { figure: formatNumber(wind.kt), unit: `kt ${gusts}${from}` } : { figure: 'Calm', code: true as const }), ...good,
    under: { wire: 'emg.wind.age', text: formatAge(wind.at, live.now(s)) }, more: { title: at.label, rows: [row(at.wire, 'Report', `made at ${formatTime(wind.at)}`)] },
  };
}

function runwayOf(a: Near, good: Good): StageValue {
  const at = { wire: 'emg.runway', label: 'Runway' } as const, more: StageList = { title: at.label, rows: [
    row(at.wire, 'Which', a.runway ? 'The longest there.' : 'Not in the list of runways.'), row(at.wire, 'Not known', "wayPoint doesn't know if it is open or long enough for your aircraft."),
  ] };
  return a.runway && a.lengthFt ? { ...at, figure: a.runway, code: true, under: { wire: 'emg.runway.length', text: metres(a.lengthFt) }, ...good, more } : { ...at, figure: null, state: 'sign', sign: 'length not known', more };
}

/** The aircraft, and the airport it is about ahead of it. */
function lineOf(s: Snapshot, page: Page, to: string | null): LineModel {
  const ground = live.stage(s) === 'taxiOut' || live.stage(s) === 'taxiIn', placed = !page.lost && live.emergency(s)?.none !== 'noPlace', at = ground ? TAXI_OUT : HERE, ahead = !ground && to !== null;
  return {
    start: gateAt.off, own: null, marks: [], away: null, winds: [], heights: ground ? [] : [[gateAt.off, 1], [HERE, 1], [gateAt.ld, 0], [gateAt.on, 0]],
    nodes: ahead ? [{ id: 'ld', at: gateAt.ld, icon: 'landing', label: to, note: null, time: null, state: 'ahead', above: false }] : [],
    stretches: [{ from: gateAt.off, to: at, kind: 'flown', label: null }, ...(ahead ? [{ from: at, to: gateAt.on, kind: 'aheadUnknown' as const, label: null }] : [])],
    aircraft: { at, placed, pitch: 0, type: live.aircraftType(s)?.value ?? live.planType(s) ?? null, gear: ground, dim: !placed }, camera: { from: gateAt.off, to: gateAt.on, rise: 0.35 },
  };
}

/** A controller's message is told by nothing else while its notification waits, so it stands under the line, as it was sent. */
function withMessage(s: Snapshot, page: Page, d: StageDrawing): StageDrawing {
  const flight = live.flightId(s), call = page.lost || !flight || ((dropped(s) || awayOf(s, page, 0)) && !canAnswer(s)) ? null : callOf(s);
  return call ? { ...d, step: { ...d.step!, ways: [], questions: [question('stage', d.sentence!, d.step!.ways as StageButton[]), question('call', call.sentence, [{ press: 'atc.clear', label: 'Clear', icon: null, args: { flight }, disabled: false }])] } } : d;
}
/** What stands beside the sentence: only the way to the other view. */
const beside = (...ways: (StageButton | null)[]): StageAsk => ({ act: null, under: 'aircraft', steps: [], work: false, moves: null, ways: ways.filter((w) => w !== null), copies: [], wrong: false });
const NO_BUTTONS = { filled: null, quiet: null, link: null };
const said = (s: Snapshot, page: Page, second?: string): StageSentence => (page.lost ? notAnswering(s, page) : { tone: 'plain', icon: 'info', text: NOTHING_SENT, ...(second && { second }) });

function nearest(s: Snapshot, page: Page): StageDrawing {
  const { nearest: all, none: missing } = live.emergency(s)!, leads = leading(all), i = Math.max(0, leads.findIndex((a) => a.icao === page.near)), a = leads[i], next = leads[(i + 1) % leads.length], good: Good = page.lost ? { state: 'stale', at: null, said: true } : { state: 'ok' };
  const list: StageList = { title: 'Airports near you', rows: [...(callOf(s)?.rows ?? []), ...all.map((x) => row('emg.near', x.icao, [x.name, x.small && 'small airfield', miles(x.nm), runwayText(x)].filter(Boolean).join(', ')))] }, why = missing ? none[missing] : null;
  const lead: StageValue = a ? { wire: 'emg.near', label: i ? 'Airport' : nearestLabel(all), figure: a.icao, unit: miles(a.nm), code: true, lead: true, ...good, more: list }
    : { wire: 'emg.near', label: NEAREST, figure: null, state: 'sign', sign: why?.sign ?? none.noPlace.sign, lead: true, more: list };
  const line = lineOf(s, page, a?.icao ?? null), picture = pictureOf(line, headOf(s), null);
  return {
    sentence: said(s, page, why?.why), values: a ? [lead, runwayOf(a, good), windOf(a, s, good)] : [lead], list, planSource: planSource(s), stops: line.nodes.length ? { ld: list } : {}, buttons: NO_BUTTONS, line,
    picture: a ? { ...picture, label: `The way to ${a.icao} as one line` } : picture, net: netOf(s, page), atc: null, calls: false, clear: null, ways: { outs: [], menu: [] }, activity: null, bare: true as const,
    step: beside(
      leads.length > 1 ? { press: 'emg.next', label: nextLabel(all, next, leads[0]), icon: 'arrow-right', args: { icao: next.icao }, disabled: false } : null,
      { press: 'emg.all', label: 'Show everything', icon: 'undo', args: { flight: live.flightId(s) }, disabled: false },
    ),
  };
}

export const inEmergency = (s: Snapshot): boolean => !!live.emergency(s);
/** The page of an emergency, or the stage as it is with everything held that asks, counts or acts. */
export function withEmergency(s: Snapshot, page: Page, d: StageDrawing): StageDrawing {
  if (!inEmergency(s)) return d;
  if (page.everything !== live.flightId(s)) return withMessage(s, page, nearest(s, page));
  const { apps: _, over: __, stop: ___, ...rest } = d;
  return withMessage(s, page, {
    ...rest, sentence: said(s, page), buttons: NO_BUTTONS, calls: false, clear: null, activity: null, ways: { ...d.ways, menu: [] },
    step: beside({ press: 'emg.all', label: nearestLabel(live.emergency(s)!.nearest), icon: 'map-pin', args: { flight: null }, disabled: false }),
  });
}

/** How the flight goes, where that is not as planned: a sign and a word in the head, with who said it and when. */
export type StageSign = { icon: string; text: string } & ({ tone: 'wrong'; list: StageList; end: { flight: string } } | { tone: 'plain'; going: GoingMore });
export function signOf(s: Snapshot): StageSign | null {
  const e = live.emergency(s), flight = live.flightId(s), wire = 'emg.sign', to = live.goingTo(s), going = to ? goingMore(s) : null;
  if (!e && going) return { icon: to!.kind === 'back' ? 'return' : 'divert', text: going.title, tone: 'plain', going };
  return e && flight ? {
    icon: 'error', text: 'Emergency', tone: 'wrong', end: { flight }, list: { title: 'Emergency', rows: [
      row(wire, e.by === 'pilot' ? 'You said it' : say('{network} showed squawk 7700'), formatTime(e.from)), row(wire, 'Ends', 'With your press, with the flight, or 2 min after the aircraft is parked.'),
      ...(going ? [row(wire, going.title, `You said it ${formatTime(to!.saidAt)}`)] : []),
    ] },
  } : null;
}
/** Off blocks and not parked yet, with the sim there: the core takes it then. */
const underWay = (s: Snapshot): boolean => live.status(s) === 'open' && !!live.active(s) && !live.staysOpen(s) && !live.mayCancel(s) && ['running', 'paused'].includes(live.sim(s) ?? '')
  && !['prepare', 'onStand'].includes(live.stage(s) ?? '');
/** The press under "More". */
export const pressOf = (s: Snapshot, lost: boolean): { on: boolean; flight: string } | null => {
  const flight = live.flightId(s), on = inEmergency(s);
  return !lost && flight && (on || underWay(s)) ? { on: !on, flight } : null;
};
