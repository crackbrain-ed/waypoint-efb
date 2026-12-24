// The lists one press away: the facts behind each value of a stage, and the list of the stage itself with all that has no value of its own
// on the screen. Each row has its id in the maps. A row whose reading is not there has the reason and no figure.
import { FUEL_UNPROVEN } from '../plan.ts';
import type { Snapshot, Value } from '../state.ts';
import { noseWords, temperatureWords } from '../weatherWords.ts';
import { hasPlan } from '../viewModel.ts';
import { degreesText, durationText, formatNumber, formatTime } from '../wire/format.ts';
import { say } from '../wire/names.ts';
import { live } from '../wire/select.ts';
import { readText } from './old.ts';
import type { Page } from './values.ts';

export interface StageRow { wire: string; label: string; text: string }
export interface StageList { title: string; rows: StageRow[] }

const kilos = (n: number) => `${formatNumber(n)} kg`;
const row = (wire: string, label: string, text: string): StageRow => ({ wire, label, text });
const from = (source: string, when: string | null): StageRow => row('more.source', 'Read from', when ? `${source}, ${when}` : source);
const measured = (text: string, label = 'How it is measured'): StageRow => row('more.method', label, text);

type Read = { at: string | null; good: { state: string } };
const ofSim = (s: Snapshot, r: Read): StageRow => from('the sim', readText(r.at, live.now(s), r.good.state === 'stale'));
const old = (s: Snapshot, page: Page) => page.lost || live.sim(s) !== 'running';
const ofPlace = (s: Snapshot, page: Page): StageRow => from("the plan's route and the sim's position", readText(live.simReadAt(s), live.now(s), old(s, page)));

/** The facts behind each value: what belongs to it, where it is read from and when, and how it is measured. */
export const ownList = {
  toGo: (s: Snapshot, page: Page): StageList => ({
    title: 'To go', rows: [ofPlace(s, page), measured("Computed by wayPoint on the plan's route: the distance between the plan's points from where you are.")],
  }),
  level: (s: Snapshot, _: Page, read: Read, high: boolean): StageList => ({
    title: 'Level', rows: [ofSim(s, read), measured(high ? 'Pressure altitude, shown as a flight level.' : 'Altitude as the sim reads it.')],
  }),
  airspeed: (s: Snapshot, _: Page, read: Read, mach: boolean): StageList => ({
    title: 'IAS', rows: [ofSim(s, read), measured(mach ? 'Indicated airspeed and Mach number as the sim reads them.' : 'Indicated airspeed as the sim reads it.')],
  }),
  groundSpeed: (s: Snapshot, _: Page, read: Read): StageList => ({ title: 'Ground speed', rows: [ofSim(s, read), measured('Ground speed as the sim reads it.')] }),
  /** Against the track only while it is read now. */
  wind: (s: Snapshot, page: Page, deg: Read & { n: number }, kt: Read & { n: number }, track: number | null): StageList => ({
    title: 'Wind', rows: [
      row('air.wind', 'Direction, true', degreesText(deg.n)),
      ...(track === null || old(s, page) || kt.good.state === 'stale' || deg.good.state === 'stale' ? [] : [row('more.wind.nose', 'Against the track', noseWords(deg.n, kt.n, track))]),
      ofSim(s, kt), measured('The wind the sim has at the aircraft.'),
    ],
  }),
  fuel: (s: Snapshot, unread: boolean): StageList => {
    const landing = live.planLandingFuel(s), taken = live.planTakenAt(s);
    return {
      title: 'Fuel', rows: [
        ...(landing == null ? [] : [row('more.fuel.landing', 'Landing fuel, plan', kilos(landing))]),
        ...(unread ? [row('more.why', 'Not read now', live.toGo(s) == null ? notPlaced(s) : 'Not on the plan.')] : []),
        ...(taken ? [from(say('the plan from {planner}'), `read ${formatTime(taken)}`)] : []),
        measured(`The plan's fuel at the last point passed. ${FUEL_UNPROVEN}${live.planConverted(s) ? ' Weights converted from pounds.' : ''}`),
      ],
    };
  },
  landing: (s: Snapshot, page: Page): StageList => ({
    title: 'Landing', rows: [ofPlace(s, page), measured('An estimate from the distance to go and the speed over the ground.')],
  }),
};

/** Why there is no distance to go. The core's own reason where it gives one. */
const notPlaced = (s: Snapshot): string => live.notPlaced(s) ?? "wayPoint can't place you on the plan's route.";
const NOT_REPORTED = "The aircraft doesn't report it.";

/** A row of the sim's: its text, and when it was read last if that is old. */
const simRow = (s: Snapshot, page: Page, wire: string, label: string, text: string, v?: Value): StageRow => {
  const stale = old(s, page) || v?.state === 'stale', when = stale ? readText(v?.at ?? live.simReadAt(s), live.now(s), true) : null;
  return row(wire, label, when ? `${text}, ${when}` : text);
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
function unread(s: Snapshot): StageRow[] {
  const gone: [label: string, there: boolean][] = [
    ['Level', number(live.pressureAltitude(s)) !== null || number(live.altitude(s)) !== null], ['IAS', number(live.indicatedSpeed(s)) !== null], ['Ground speed', number(live.groundSpeed(s)) !== null],
    ['Wind', number(live.windFrom(s)) !== null && number(live.windSpeed(s)) !== null], ['Outside air', number(live.outsideAir(s)) !== null],
  ];
  return gone.filter(([, there]) => !there).map(([label]) => row('more.why', `${label}, not read now`, NOT_REPORTED));
}

/** The list of cruise: what the large value stands for first, then what has no value of its own on the screen. */
export function cruiseList(s: Snapshot, page: Page): StageList {
  const minutes = live.toGoMinutes(s), took = live.takeOffAt(s), track = live.track(s), flown = live.flown(s), air = live.outsideAir(s), degrees = number(air), placed = live.toGo(s) != null;
  // It stands where the sim stands: a time that runs on would say more than was read.
  const until = (live.sim(s) === 'paused' ? live.simSince(s) : live.simReadAt(s)) ?? live.now(s);
  const planned = !!live.plan(s) || hasPlan(live.start(s)?.scenario);
  return {
    title: 'Cruise', rows: [
      ...(minutes == null ? [] : [simRow(s, page, 'more.togo.in', 'To go', `in ${durationText(minutes * 60000)}`)]),
      ...(!placed && planned ? [row('more.why', 'To go, not read now', notPlaced(s))] : []),
      ...autopilot(s, page),
      ...(track == null ? [] : [simRow(s, page, 'more.track', 'Track, true', degreesText(track))]),
      ...(took ? [row('more.air', 'In the air', durationText(Date.parse(until) - Date.parse(took)))] : []),
      ...(placed || flown == null ? [] : [simRow(s, page, 'more.flown', 'Flown', `${formatNumber(flown)} nm`)]),
      ...(degrees === null ? [] : [simRow(s, page, 'more.oat', 'Outside air', temperatureWords(degrees), air), measured('The outside air the sim has at the aircraft.', 'How the outside air is read')]),
      ...unread(s),
    ],
  };
}
