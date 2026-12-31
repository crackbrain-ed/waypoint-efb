// The lists one press away: the facts behind each value of a stage, and the list of the stage itself with all that has no value of its own
// on the screen. Each row has its id in the maps. A row whose reading is not there has the reason and no figure.
import { flapsText, level as levelText } from '../openLeg.ts';
import { FUEL_UNPROVEN } from '../plan.ts';
import type { Snapshot, Value } from '../state.ts';
import { noseWords, temperatureWords } from '../weatherWords.ts';
import { hasPlan, reasonText } from '../viewModel.ts';
import { degreesText, durationText, formatNumber, formatTime, inAbout, weight, weightText } from '../wire/format.ts';
import { say } from '../wire/names.ts';
import { live } from '../wire/select.ts';
import { altimeterRows } from './altimeter.ts';
import type { StageButton } from './buttons.ts';
import { lastRead } from './old.ts';
import { sectorRows } from './sector.ts';
import { offPlan, ON_PLAN, timeSaid, type Page } from './values.ts';
import type { Ofp } from './ways.ts';

/** One that comes from the plan and not from a reading carries its tag, so that nobody takes it for one. */
export interface StageRow { wire: string; label: string; text: string; tag?: 'plan'; /** What it was, for a moment after it changed. */ was?: string; /** A sign before the label, and its name for a screen reader. */ icon?: string; iconSaid?: string; /** The sign of the app it is about. */ app?: AppSign; /** Only that the plan was read, and when: the heading of the plan's rows says it (planPart.ts). */ source?: true; /** It explains the time the list is about. */ about?: true }
export interface AppSign { icon: string; state: 'dim' | 'lit' | 'failed' }
/** `presses` stand under the rows; `charts` and `ofp`: the ways to the charts and to the printed plan too. */
export interface StageList { title: string; rows: StageRow[]; presses?: StageButton[]; charts?: boolean; /** The address of the printed plan. */ ofp?: Ofp }
/** What stands under the rows, for a list that is put together anew. */
export const underRows = ({ presses, charts, ofp }: StageList): Partial<StageList> => ({ ...(presses?.length && { presses }), ...(charts && { charts }), ...(ofp && { ofp }) });

export const row = (wire: string, label: string, text: string): StageRow => ({ wire, label, text });
export const planRow = (wire: string, label: string, text: string | null | undefined | false): StageRow[] => (text ? [{ ...row(wire, label, text), tag: 'plan' }] : []);
/** In the unit of the flight's plan. */
export const planWeight = (s: Snapshot, kg: number | null | undefined) => (kg == null ? null : weightText(kg, live.planConverted(s)));
/** The same as the figure of a value. */
export const planFigure = (s: Snapshot, kg: number) => { const { text, unit } = weight(kg, live.planConverted(s)); return { figure: text, unit }; };
export const from = (source: string, when: string | null): StageRow => row('more.source', 'Read from', when ? `${source}, ${when}` : source);
export const measured = (text: string, label = 'How it is measured'): StageRow => row('more.method', label, text);
export const aboutTime = (text: string): StageRow => ({ ...measured(text), about: true });

type Read = { at: string | null; good: { state: string } };
/** Where a value is from is said only while it is old, with the time it was read. */
export const fromOld = (s: Snapshot, source: string, at: string | null, stale: boolean): StageRow[] => (stale ? [from(source, lastRead(at, live.now(s)))] : []);
/** "wayPoint isn't answering. The values were read at ..." has the time already. */
export const saidAbove = (s: Snapshot, page: Page, at: string | null): boolean => page.lost && timeSaid(at, live.simReadAt(s));
/** What is made of several readings is as old as the first old one of them. */
const ofSim = (s: Snapshot, page: Page, ...all: Read[]): StageRow[] => { const r = all.find((x) => x.good.state === 'stale' && !saidAbove(s, page, x.at)); return r ? fromOld(s, 'the sim', r.at, true) : []; };
const old = (s: Snapshot, page: Page) => page.lost || live.sim(s) !== 'running';
const ofPlace = (s: Snapshot, page: Page): StageRow[] => fromOld(s, live.goingTo(s) ? "the sim's position" : "the planned route and the sim's position", live.simReadAt(s), old(s, page) && !saidAbove(s, page, live.simReadAt(s)));

/** The facts behind each value: what belongs to it, how it is worked out, and when it was read if that is old. */
export const ownList = {
  toGo: (s: Snapshot, page: Page): StageList => ({
    title: 'To go', rows: [...ofPlace(s, page), measured(live.goingTo(s) ? 'Straight there, from where you are.' : 'Along the planned route, from where you are.')],
  }),
  level: (s: Snapshot, page: Page, read: Read, down: boolean): StageList => ({
    title: 'Level', rows: [...againstPlan(s, page), ...planRow('air.level.plan', 'Plan here', levelText(live.plannedLevel(s))), ...planRow('more.cruise', 'Cruise level', !down && levelText(live.plan(s)?.initialAltitudeFt)), ...altimeterRows(s, page), ...ofSim(s, page, read)],
  }),
  airspeed: (s: Snapshot, page: Page, ...read: Read[]): StageList => ({ title: 'IAS', rows: ofSim(s, page, ...read) }),
  groundSpeed: (s: Snapshot, page: Page, read: Read): StageList => ({ title: 'Ground speed', rows: ofSim(s, page, read) }),
  verticalSpeed: (s: Snapshot, page: Page, read: Read, three: boolean): StageList => ({
    title: 'Vertical speed', rows: [...(three ? threeDegrees(s, page) : []), ...ofSim(s, page, read)],
  }),
  /** Against the track only while it is read now. */
  wind: (s: Snapshot, page: Page, deg: Read & { n: number }, kt: Read & { n: number }, track: number | null, wire: 'air.wind' | 'txo.wind' = 'air.wind'): StageList => ({
    title: 'Wind', rows: [
      row(wire, 'Direction, true', degreesText(deg.n)),
      ...(track === null || old(s, page) || kt.good.state === 'stale' || deg.good.state === 'stale' ? [] : [row('more.wind.nose', 'Against the track', noseWords(deg.n, kt.n, track))]),
      ...ofSim(s, page, deg, kt),
      // On the ground it is not the wind of the airport's report.
      ...(wire === 'txo.wind' ? [measured('The wind the sim has at the aircraft.')] : []),
    ],
  }),
  fuel: (s: Snapshot, unread: boolean): StageList => {
    const landing = live.planLandingFuel(s);
    return {
      title: 'Fuel', rows: [
        ...planRow('more.fuel.landing', 'Landing fuel', planWeight(s, landing)),
        ...(unread ? [row('more.why', 'Not read now', live.toGo(s) == null ? notPlaced(s) : 'Not on the plan.')] : []),
        ...ofPlan(s),
        measured(`The plan's fuel at the last waypoint passed. ${FUEL_UNPROVEN}`),
      ],
    };
  },
  landing: (s: Snapshot, page: Page): StageList => ({
    title: 'Landing', rows: ofPlace(s, page),
  }),
};

/** The plan, and when it was read. */
export const ofPlan = (s: Snapshot): StageRow[] => { const taken = live.planTakenAt(s); return taken ? [{ ...row('more.source', 'From the plan', `${say('{planner}')}, read ${formatTime(taken)}`), source: true }] : []; };
/** How far the aircraft is above or below the plan. Of an old reading nothing is compared. */
function againstPlan(s: Snapshot, page: Page): StageRow[] {
  const off = old(s, page) ? null : offPlan(s, page);
  return off === null ? [] : [row('more.level.off', 'Against the plan', Math.abs(off) < ON_PLAN ? 'On the plan' : `${formatNumber(Math.abs(off))} ft ${off > 0 ? 'above' : 'below'} the plan`)];
}
/** Five times the ground speed is the sink rate of a path of 3 degrees. */
export function threeDegrees(s: Snapshot, page: Page): StageRow[] {
  const gs = old(s, page) ? null : number(live.groundSpeed(s));
  return gs === null || gs < 40 ? [] : [row('more.vs.three', 'For 3 degrees', `about ${formatNumber(Math.round(gs / 2) * 10)} ft/min`)];
}

/** Why there is no distance to go. The core's own reason where it gives one. */
export const notPlaced = (s: Snapshot): string => live.notPlaced(s) ?? "wayPoint can't place you on the planned route.";
const NOT_REPORTED = "The aircraft doesn't report it.";
/** Without the sim it is not the aircraft that keeps it back. */
const whyNot = (s: Snapshot, v: Value | undefined): string => (v?.reason === 'simOff' ? `${reasonText(s, 'simOff')}.` : NOT_REPORTED);

/** A row of the sim's: its text, and when it was read last if that is old. */
export const simRow = (s: Snapshot, page: Page, wire: string, label: string, text: string, v?: Value): StageRow => {
  const at = v?.at ?? live.simReadAt(s) ?? null, stale = (old(s, page) || v?.state === 'stale') && !saidAbove(s, page, at);
  return row(wire, label, stale ? `${text}, ${lastRead(at, live.now(s))}` : text);
};

function autopilot(s: Snapshot, page: Page): StageRow[] {
  const v = live.autopilot(s), on = v && v.state !== 'unavailable' && typeof v.value === 'boolean' ? v.value : null;
  // A 0 was read, and nothing in this flight showed that the aircraft drives it: its meaning is not known.
  if (on === null && v?.reason === 'notDriven') {
    return [row('air.autopilot', 'Autopilot', 'Not seen on yet in this flight.'), measured("The sim's switch reads 0. That can mean off, or that this aircraft doesn't report it.", 'How the autopilot is read')];
  }
  if (on === null) return [row('air.autopilot', 'Autopilot', "This aircraft doesn't report its autopilot.")];
  return [simRow(s, page, 'air.autopilot', 'Autopilot', on ? 'On' : 'Off', v), measured("The sim's autopilot switch. Off is said only once it was on in this flight.", 'How the autopilot is read')];
}

const number = (v: Value | undefined): number | null => (v && v.state !== 'unavailable' && typeof v.value === 'number' && Number.isFinite(v.value) ? v.value : null);

/** What the sim does not give now closes its place on the screen. Here it says why. */
function unread(s: Snapshot, rate: boolean): StageRow[] {
  const gone: [label: string, there: boolean][] = [
    ['Level', number(live.pressureAltitude(s)) !== null || number(live.altitude(s)) !== null], ['IAS', number(live.indicatedSpeed(s)) !== null], ['Ground speed', number(live.groundSpeed(s)) !== null],
    ['Wind', number(live.windFrom(s)) !== null && number(live.windSpeed(s)) !== null], ['OAT', number(live.outsideAir(s)) !== null], ...(rate ? [['Vertical speed', number(live.verticalSpeed(s)) !== null] as [string, boolean]] : []),
  ];
  return gone.filter(([, there]) => !there).map(([label]) => row('more.why', `${label}, not read now`, whyNot(s, live.groundSpeed(s))));
}

const told = (v: Value | undefined) => (v?.state === 'unavailable' ? undefined : v?.value);
/** The lever's place, in words. In the climb it stands until the flaps are up. */
export function flaps(s: Snapshot, page: Page, untilUp = false): StageRow[] {
  const v = live.flaps(s), at = number(v), text = flapsText(at, told(live.flapName(s)), told(live.flapPositions(s)));
  if (untilUp && at === 0) return [];
  if (text === null) return [row('more.why', 'Flaps, not read now', whyNot(s, v))];
  return [simRow(s, page, 'air.flaps', 'Flaps', text, v), measured('The position of the flap lever, read from the sim. Not the flaps themselves.', 'How the flaps are read')];
}

/** Until when a time that is still running is told. It stands where the sim stands: one that runs on would say more than was read. */
export const runsUntil = (s: Snapshot): number => Date.parse((live.sim(s) === 'paused' ? live.simSince(s) : live.simReadAt(s)) ?? live.now(s));

/** The points of the plan ahead, without its tops: those are stops of the line. */
export const pointsAhead = (s: Snapshot) => (live.upcoming(s) ?? []).filter(({ ident }) => ident !== 'TOC' && ident !== 'TOD' && ident !== live.planTo(s));
/** So many of them are told. */
const POINTS = 3;
const points = (s: Snapshot): StageRow[] => pointsAhead(s).slice(0, POINTS).flatMap((p) =>
  planRow('air.next', p.ident, [`${formatNumber(p.distanceNm)} NM`, p.minutes !== null && inAbout(Math.round(p.minutes)), levelText(p.altitudeFt)].filter(Boolean).join(', ')));

/** The list of a stage in the air: what the large value stands for first, then what has no value of its own on the screen, last what only this stage has. */
export function airList(s: Snapshot, page: Page, title: string, { cruise = false, ahead = cruise, more = [] }: { cruise?: boolean; /** With what the sector ahead has: in the climb and the cruise. */ ahead?: boolean; more?: StageRow[] } = {}): StageList {
  const nm = live.toGo(s), minutes = live.toGoMinutes(s), way = [cruise || nm == null ? null : `${formatNumber(nm)} NM`, minutes == null ? null : inAbout(minutes)].filter(Boolean).join(', '),
    took = live.takeOffAt(s), track = live.track(s), flown = live.flown(s), air = live.outsideAir(s), degrees = number(air), placed = nm != null;
  const planned = !!live.plan(s) || hasPlan(live.start(s)?.scenario);
  return {
    title, rows: [
      ...(way ? [simRow(s, page, 'more.togo.in', 'To go', way)] : []),
      ...(!placed && planned ? [row('more.why', 'To go, not read now', notPlaced(s))] : []),
      ...(ahead && !live.goingTo(s) ? sectorRows(s, page) : []), ...autopilot(s, page),
      ...(track == null ? [] : [simRow(s, page, 'more.track', 'Track, true', degreesText(track))]),
      ...(took ? [simRow(s, page, 'more.air', 'In the air', durationText(runsUntil(s) - Date.parse(took)))] : []),
      ...(placed || flown == null ? [] : [simRow(s, page, 'more.flown', 'Flown', `${formatNumber(flown)} NM`)]),
      ...(degrees === null ? [] : [simRow(s, page, 'more.oat', 'OAT', temperatureWords(degrees), air)]),
      ...points(s), ...more, ...unread(s, !cruise),
    ],
  };
}
