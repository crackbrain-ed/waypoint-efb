// The open leg of the flight screen, per stage: its title and line, its values, what its picture draws, and the rows of the
// box beside it. From a snapshot alone. Every figure stands once on the page, names its source, and one that can't be read
// says so. Nothing is drawn here.
import { warningSay } from './brief.ts';
import { screenStage, type AlsoRow, type Measure, type ScreenStage, type Text, type Vital } from './flightScreen.ts';
import { FUEL_UNPROVEN } from './plan.ts';
import type { AirportNetwork, AirportWeather, LoadItem, RoutePlace, Snapshot, StageId, Value } from './state.ts';
import { hasPlan, networkOf, reasonText, waitingForFlight } from './viewModel.ts';
import { altitudeText, degreesText, durationText, formatAge, formatNumber, formatTime, inPlanUnit, staleWords, verticalSpeedText, weight, weightText } from './wire/format.ts';
import { approachWords, noseWords, roughly, sourceWords, temperatureWords } from './weatherWords.ts';

export interface Service {
  id: 'fuel' | 'cargo' | 'boarding'; icon: string; name: string;
  state: 'notYet' | 'called' | 'running' | 'done' | 'none' | 'cantTell'; word: string;
  /** How much is loaded, while it runs and once it is done; `plan` is how much the plan has, never a reading. `planned`: `now` itself is the plan's, as none was read. Null: not told. */
  count: { now: string; unit: string | null; plan: string | null; planned?: true } | null;
  /** 0 to 1, only where the count has something to be a part of. */
  share: number | null;
  /** The one sentence a screen reader gets. */
  spoken: string;
}
export interface RouteMark { ident: string; nm: number; minutes: number | null }
/** What the picture draws. A wind is where it comes from, clockwise from straight ahead. */
export type Instrument =
  | { kind: 'stand'; aircraft: boolean; services: Service[]; parked: boolean }
  | { kind: 'runway'; landing: boolean; runway: string | null; outline: boolean; letter: string | null; wind: number | null; aircraft: boolean;
    /** Why the runway is the plan's, and whether the wind is the one at the ground. */
    note: string; surface: boolean }
  | { kind: 'climb'; nowFt: number | null; hereFt: number | null; topFt: number | null }
  | { kind: 'route'; marks: RouteMark[]; end: RouteMark | null; wind: number | null;
    /** The stretch a warning covers, in miles ahead. */
    warned: { fromNm: number; toNm: number } | null }
  | { kind: 'path'; nowFt: number | null; levels: { ident: string; nm: number; ft: number }[] };

export interface OpenLeg {
  stage: ScreenStage;
  /** The stage it draws: behind a question, the one the flight stopped in. */
  leg: StageId | 'unknown';
  title: string; icon: string; say: string | null;
  /** What is said is a warning about the route. */
  warn: 'storms' | 'turbulence' | null;
  values: Vital[];
  /** Under the values: which of them the plan gives, and since when. */
  group: string | null;
  /** `ias` and `mach`: the one place the indicated airspeed and the Mach number stand. `faint`: what it rests on is old. */
  instrument: { view: Instrument; label: string; ias: number | null; mach: string | null; faint: boolean } | null;
  also: AlsoRow[];
  /** The sim's wind and air at the aircraft, for the weather box; null where it isn't told of the way ahead. */
  here: Vital[] | null;
}

const titles: Record<StageId | 'unknown', { title: string; icon: string }> = {
  prepare: { title: 'On stand', icon: 'stage-prepare' }, taxiOut: { title: 'Taxi out', icon: 'stage-taxi-out' },
  climb: { title: 'Climbing', icon: 'stage-climb' }, cruise: { title: 'Cruise', icon: 'stage-cruise' },
  descent: { title: 'Descent', icon: 'stage-descent' }, approach: { title: 'Approach', icon: 'stage-approach' },
  taxiIn: { title: 'Taxi in', icon: 'stage-taxi-in' }, onStand: { title: 'On stand', icon: 'stage-on-stand' },
  unknown: { title: 'Stage not known', icon: 'unknown' },
};

export interface RunwayInUse { runway: string | null; from: 'atis' | 'plan' | null; note: string }

/** The runway the ATIS names, the plan's one where it names several; else the plan's, said to be the plan's. Off the network `offline` is the plan's. */
export function runwayOf(airport: AirportNetwork | null | undefined, departing: boolean, offline: string | null = null): RunwayInUse {
  if (!airport) return { runway: offline, from: offline ? 'plan' : null, note: '' };
  const { atis, plannedRunway: plan } = airport;
  const told = departing ? atis.departure : atis.landing;
  const runway = plan && told.includes(plan) ? plan : told[0] ?? null;
  if (atis.state === 'online' && runway) return { runway, from: 'atis', note: `ATIS${atis.letter ? ` ${atis.letter}` : ''}` };
  const note = atis.state === 'online' ? 'The ATIS names none' : atis.state === 'none' ? 'No ATIS online' : 'ATIS not read';
  return { runway: plan, from: plan ? 'plan' : null, note };
}

/** A runway's direction from its number: near magnetic, good to a few degrees. */
export function runwayDeg(runway: string | null): number | null {
  const n = Number(/^(\d{2})[LCR]?$/.exec(runway ?? '')?.[1] ?? NaN);
  return n >= 1 && n <= 36 ? n * 10 : null;
}

const turn = (from: number, to: number) => (((from - to) % 360) + 360) % 360;

const loadStates: Record<LoadItem['state'], Service['state'] | null> = {
  absent: null, notYet: 'notYet', unavailable: 'none', called: 'called', running: 'running', done: 'done', cantTell: 'cantTell',
};

/** A figure from the snapshot, or null: what is not a number is never drawn. */
const figure = (n: unknown, least: number, most = Infinity) => (typeof n === 'number' && Number.isFinite(n) && n >= least && n <= most ? n : null);

/** What GSX says of each service it is proven to tell, in an order that never changes: fuel, cargo, passengers. Empty without GSX. */
export function services(s: Snapshot): Service[] {
  const loading = s.flight?.loading;
  if (!loading) return [];
  const of = (id: Service['id'], icon: string, name: string, item: LoadItem, running: string, now: number | null, plan: number | null, unit: string | null, shown = now): Service[] => {
    const state = loadStates[item.state];
    if (!state) return [];
    const word = { notYet: 'Not yet', called: 'Called', running, done: 'Done', none: item.words.startsWith('Bypassed') ? 'Skipped' : 'Not available', cantTell: 'Not known' }[state];
    const done = state === 'done', aim = plan === null ? null : formatNumber(plan);
    const count: Service['count'] = (done || state === 'running') && now !== null ? { now: formatNumber(shown!), unit, plan: plan ? aim : null } : done && aim !== null ? { now: aim, unit, plan: null, planned: true } : null;
    const [whole, tail] = [id === 'cargo' ? 100 : plan, unit ? ` ${unit}` : ''];
    return [{
      id, icon, name, state, word, count,
      share: done ? (count ? 1 : null) : count && whole ? Math.min(1, now! / whole) : null,
      spoken: `${name}${count?.planned ? ', plan' : ''}: ${!count ? (done ? 'no reading' : word) : count.plan === null || (done && id === 'fuel') ? `${count.now}${tail}` : `${count.now} of the ${count.plan}${tail} on the plan`}.`,
    }];
  };
  const { boarding, refuel } = loading;
  const pounds = s.flight?.plan?.converted, shown = (kg: number | null) => (kg === null ? null : inPlanUnit(kg, pounds));
  const fuelKg = figure(loading.fuelNowKg, 1), targetKg = figure(loading.fuelPlanKg, 1), fuel = shown(fuelKg), target = shown(targetKg);
  const cargo = figure(loading.cargoPercent, 1, 100);
  return [
    // Fuel in whole tens, rounded down so it never says more than is loaded: the last digit would flip with every reading
    // and tell nothing. Once the plan's fuel is there, no less than that is said. The bar goes by the reading itself.
    ...of('fuel', 'fuel', 'Fuel', refuel, 'Refuelling', fuel, target, weight(0, pounds).unit,
      // The hair keeps a whole ten that went through kilograms.
      fuel === null ? null : Math.max(Math.floor(fuel / 10 + 1e-6) * 10, targetKg !== null && fuelKg! >= targetKg ? target! : 0)),
    // GSX loads the cargo with the boarding and has no state for it.
    ...of('cargo', 'briefcase', 'Cargo', boarding, 'Loading', cargo, null, '%'),
    ...of('boarding', 'passengers', 'Passengers', boarding, 'Boarding', figure(loading.boarded, 0), figure(loading.paxPlanned, 0), null),
  ];
}

export const level = (ft: number | null | undefined): string | null => {
  const t = ft == null ? null : altitudeText(ft, ft);
  return t && [t.text, t.unit].filter(Boolean).join(' ');
};
const asText = (t: { text: string; unit: string } | null): Text[] | null => t && [{ text: t.text, unit: t.unit || undefined }];
const topIdents = ['TOC', 'TOD'];

/** The Mach number stands under the airspeed from this flight level up. A placeholder. */
const MACH_FROM = 250;
/** "M .78". Null for anything that is no Mach number, so nothing broken is drawn. */
export function machText(mach: unknown): string | null {
  if (typeof mach !== 'number' || !(mach > 0) || mach > 3) return null;
  const text = mach.toFixed(2);
  return text === '0.00' ? null : `M ${text.replace(/^0/, '')}`;
}
/** The lever's place in words: up, its name from the core's table, else its number. Never a name from the type. */
export function flapsText(index: unknown, name: unknown, positions: unknown): string | null {
  if (!Number.isInteger(index) || (index as number) < 0) return null;
  if (index === 0) return 'Up';
  if (typeof name === 'string' && name) return name;
  return `Position ${index}${Number.isInteger(positions) && (positions as number) >= (index as number) ? ` of ${positions}` : ''}`;
}

const TOUCH = "Rate, pitch and bank are the sim's own values at main wheel contact. G is the highest the sim reported from just before the contact to 2 seconds after it.";
const TOUCH_FOOT = "Your airline's tracker may show a different figure: it measures in its own way.";

function runwayWords({ runway, from, note }: RunwayInUse, landing: boolean, wind: string | null, aloft: boolean): string {
  const said = note ? ` ${note}.` : '';
  if (!runway) return `The runway is not known.${said}`;
  const what = from === 'atis' ? `Runway ${runway} from above, ${landing ? 'landing' : 'take-off'} direction up.${said}`
    : `Runway ${runway} from above as an outline: it is the plan's runway.${said}`;
  const which = !landing ? 'wind' : aloft ? "wind at the aircraft's level" : 'surface wind';
  return [what, wind && `The ${which} comes ${wind}.`, 'Directions are rough.'].filter(Boolean).join(' ');
}

export function openLeg(s: Snapshot, lost: boolean): OpenLeg {
  const stage = screenStage(s);
  const flight = s.flight;
  const interrupted = flight?.interruption ?? null;
  const leg: StageId | 'unknown' = stage === 'resume' || stage === 'unknown' ? interrupted?.stageBefore ?? s.stage.id ?? 'unknown' : stage;
  const net = networkOf(flight?.start?.scenario);
  const figures = flight?.figures;
  const plan = flight?.plan ?? null;
  const planless = !plan || !hasPlan(flight?.start?.scenario);
  const place: RoutePlace | null = flight?.place && !('cantTell' in flight.place) ? flight.place : null;
  const unplaced = flight?.place && 'cantTell' in flight.place ? flight.place.cantTell : "wayPoint can't place you on the planned route.";
  const network = flight?.network ?? null;
  const [departure, arrival] = [flight?.weather?.departure ?? null, flight?.weather?.arrival ?? null];

  const silent = s.sim.state === 'noData' && !waitingForFlight(s);
  const stale = lost || !!interrupted || s.sim.state === 'paused' || silent;
  const since = Date.parse(interrupted?.at ?? s.sim.since);
  const staleFlag = lost ? 'Stale' : staleWords('Stale', (Date.parse(s.now) - since) / 1000);
  // Running figures stop at the last sample.
  const until = Date.parse((s.sim.state === 'paused' ? s.sim.since : s.sim.lastSampleAt) ?? s.now);
  const old = stale ? { state: 'stale' as const } : {};

  const value = (key: string): Value => s.values[key] ?? { value: null, state: 'unavailable', at: null, reason: 'notReported' };
  const num = (key: string) => (typeof value(key).value === 'number' ? (value(key).value as number) : null);

  const tile = (key: string, label: string, icon: string, shown: Text[] | null, measure: Measure, more: Partial<Vital> = {}): Vital => ({
    key, label, icon, value: shown, state: shown ? 'ok' : 'unknown', flag: shown ? undefined : 'Not known', measure, ...more,
  });
  const none = (method: string): Measure => ({ source: 'None', age: 'no reading', stale: false, method });
  /** A value of the sim's last reading: it is as old as that reading, and says so. `missing`: what is said when the aircraft doesn't tell it. */
  const live = (key: string, label: string, icon: string, shown: Text[] | null, of: string, method: string, more: Partial<Vital> = {}, missing = "The aircraft doesn't report it."): Vital => {
    const { at, reason } = value(of);
    if (!shown) return tile(key, label, icon, null, none(method), { plan: reason === 'simOff' ? `${reasonText(s, reason)}.` : missing });
    const age = !at ? undefined : stale ? `Stale: last read ${formatTime(at)}` : formatAge(at, s.now);
    return tile(key, label, icon, shown, { source: 'MSFS', age, stale, method }, { ...(stale && { state: 'stale', flag: staleFlag }), ...more });
  };
  const planMeasure = (method: string): Measure => ({
    source: 'SimBrief plan', age: plan ? `Plan read ${formatTime(plan.pickedAt)}` : undefined, stale: false,
    method,
  });
  const planned = (key: string, label: string, icon: string, shown: Text[] | null, method: string, line?: string) =>
    tile(key, label, icon, shown, planMeasure(method), shown ? { plan: line } : { flag: 'Not on the plan' });
  const weighed = (kg: number | null | undefined): Text[] | null => (kg == null ? null : [weight(kg, plan?.converted)]);

  // What the sim reads.
  const pressure = num('pressureAltitude');
  const high = pressure !== null && pressure >= 18000;
  const nowFt = high ? pressure : num('altitude') ?? pressure;
  const altitude = (more: Partial<Vital> = {}) => live('altitude', 'Altitude', 'altitude', asText(altitudeText(pressure, num('altitude'))), high ? 'pressureAltitude' : 'altitude',
    high ? 'Pressure altitude, shown as a flight level.' : 'Altitude as the sim reads it.', more);
  const vs = num('verticalSpeed');
  const moving = vs === null ? null : verticalSpeedText(vs);
  const isLevel = moving?.word === 'Level';
  const rate = (name: string, line?: string) => live('verticalSpeed', moving && !isLevel ? moving.word : name, 'vertical-speed',
    !moving ? null : isLevel ? [{ text: 'Level' }] : [{ text: moving.text, unit: moving.unit }], 'verticalSpeed',
    'Vertical speed as the sim reads it.', { ...(isLevel && { words: true as const }), plan: line });
  const gs = num('groundSpeed');
  const groundSpeed = () => live('groundSpeed', 'Ground speed', 'speed', gs === null ? null : [{ text: formatNumber(gs), unit: 'kt' }],
    'groundSpeed', 'Read from the sim.');
  const [simFrom, simKt] = [num('windFrom'), num('windSpeed')];
  const simWind: Text[] | null = simFrom === null || simKt === null ? null : [{ text: degreesText(simFrom), unit: `${formatNumber(simKt)} kt` }];
  const track = figures?.trackDeg ?? null;
  // Both the sim's wind and the track are true; the heading is magnetic and is not used.
  const onNose = simWind && track !== null ? noseWords(simFrom!, simKt!, track) : undefined;
  const aloft = () => live('wind', 'Wind', 'wind', simWind, 'windSpeed', 'The wind the sim has at the aircraft.', { plan: onNose });

  const flaps = () => {
    const text = flapsText(value('flaps').value, value('flapName').value, value('flapPositions').value);
    return live('flaps', 'Flaps', 'flaps', text === null ? null : [{ text }], 'flaps', 'The position of the flap lever, read from the sim. Not the flaps themselves.', { words: true });
  };
  /** In the climb the lever stands until it is up; one that can't be read says so. */
  const flapsUntilUp = () => (value('flaps').value === 0 ? [] : [flaps()]);
  const autopilot = () => {
    const { value: on, reason, at } = value('autopilot');
    // A 0 was read, and nothing in this flight showed that the aircraft drives it: the reading is real, its meaning is not known.
    if (on === null && reason === 'notDriven') {
      return tile('autopilot', 'Autopilot', 'autopilot', null, {
        source: 'MSFS', age: !at ? undefined : stale ? `Stale: last read ${formatTime(at)}` : formatAge(at, s.now), stale,
        method: "The sim's autopilot switch reads 0. That can mean off, or that this aircraft doesn't report it.",
      }, { plan: "Not seen on yet, so wayPoint can't tell." });
    }
    return live('autopilot', 'Autopilot', 'autopilot', typeof on === 'boolean' ? [{ text: on ? 'On' : 'Off' }] : null, 'autopilot',
      "The sim's autopilot switch. Off is said only once it was on in this flight.", { words: true }, "This aircraft doesn't report its autopilot.");
  };

  const plannedRunway = (departing: boolean) => (departing ? plan?.originRunway : plan?.destinationRunway) ?? null;

  // What a weather report says.
  const reportMeasure = (w: AirportWeather, what: string): Measure => ({
    source: `${sourceWords(w)} · ${w.icao}`, age: w.readAt ? `read ${formatAge(w.readAt, s.now)}` : undefined, stale: stale && w.source === 'sim', method: w.source === 'sim' ? `${what} the sim has at the aircraft.` : `${what}, as the report gives it.`,
  });
  /** The sim's own weather is as old as its last reading; a report keeps its own time. */
  const aged = (w: AirportWeather): Partial<Vital> => (stale && w.source === 'sim' ? { state: 'stale', flag: staleFlag } : {});
  const noReport = (key: string, label: string, icon: string) => tile(key, label, icon, null, none('Taken from the weather report.'), { flag: 'No report' });
  const degrees = (w: AirportWeather | null) => (w?.report?.temperatureC == null ? null : temperatureWords(w.report.temperatureC));
  /** The wind at the ground. Without a report the sim's at the aircraft stands in its place, under its own name. */
  const surface = (label: string, w: AirportWeather | null, withTemperature: boolean): Vital => {
    const r = w?.report;
    if (!r || r.windKt === null) {
      return simWind ? live('wind', 'Wind here', 'wind', simWind, 'windSpeed', 'The wind the sim has at the aircraft, not at the ground.', { plan: 'From the sim' }) : noReport('wind', label, 'wind');
    }
    const shown: Text[] = r.windKt === 0 ? [{ text: 'Calm' }] : [{ text: r.windFromDeg === null ? 'Variable' : degreesText(r.windFromDeg), unit: `${r.windKt} kt` }];
    const line = [r.gustKt === null ? null : `Gusts ${r.gustKt}`, withTemperature ? degrees(w) : null].filter(Boolean).join(' · ');
    return tile('wind', label, 'wind', shown, reportMeasure(w!, 'The wind'), { plan: line || undefined, ...aged(w!) });
  };
  const qnh = (w: AirportWeather | null, transition = false): Vital => {
    const r = w?.report;
    if (r?.qnhHpa == null) return noReport('qnh', 'QNH', 'gauge');
    const line = r.qnhInHg !== null ? `${r.qnhInHg.toFixed(2)} inHg` : transition && r.transitionLevel !== null ? `Transition level ${r.transitionLevel}` : undefined;
    return tile('qnh', 'QNH', 'gauge', [{ text: String(r.qnhHpa), unit: 'hPa' }], reportMeasure(w!, 'The pressure'), { plan: line, ...aged(w!) });
  };
  const runwayTile = (airport: AirportNetwork | null | undefined, w: AirportWeather | null, departing: boolean): Vital[] => {
    // Off the network only the plan tells one; without it the tile is left out.
    const { runway, from, note } = runwayOf(airport, departing, plannedRunway(departing));
    if (!airport && !runway) return [];
    const measure: Measure = from === 'plan' ? planMeasure("The plan's runway: no ATIS says which is in use.") : {
      source: `${net} data: ${airport!.icao} ${note}`, age: airport!.atis.readAt ? `ATIS read ${formatAge(airport!.atis.readAt!, s.now)}` : undefined, stale: false,
      method: 'The runway is taken from the ATIS text as given.',
    };
    if (!runway) return [tile('runway', 'Runway', 'runway', null, measure, { plan: `${note}.` })];
    const approach = from === 'atis' && !departing && w?.source === 'atis' && w.report ? approachWords(w.report) : null;
    return [tile('runway', 'Runway', 'runway', [{ text: runway }], measure, from === 'plan' ? { state: 'plan', flag: 'plan', plan: note || undefined } : { plan: [approach, note].filter(Boolean).join(', ') })];
  };

  // The rows of the box beside the band.
  const also: AlsoRow[] = [];
  const row = (key: string, icon: string, label: string, text: string | null | undefined, more: Partial<AlsoRow> = {}) => {
    if (text != null) also.push({ key, icon, label, value: text, ...more });
  };
  const tagged = (key: string, icon: string, label: string, text: string | null | undefined) => row(key, icon, label, text, { state: 'plan' });
  const planKg = (key: string, label: string, n: number | null | undefined) => tagged(key, 'fuel', label, n == null ? null : weightText(n, plan?.converted));
  const running = (at: string) => durationText(until - Date.parse(at));
  const lasting = (a: string, b: string) => durationText(Date.parse(b) - Date.parse(a));
  const first = plan?.fixes.find((f) => !topIdents.includes(f.ident) && (f.minutesFromTakeOff ?? 0) > 0)?.ident;
  const cruiseFt = plan?.initialAltitudeFt ?? null;
  const trip = plan?.takeoffFuelKg != null && plan.landingFuelKg !== null ? plan.takeoffFuelKg - plan.landingFuelKg : null;
  const flown = () => row('flown', 'route', 'Flown', figures?.distanceNm == null ? null : `${formatNumber(figures.distanceNm)} NM`, old);
  const airborne = () => row('air', 'timer', 'In the air', figures?.takeOffAt ? running(figures.takeOffAt) : null, old);
  const trackRow = () => row('track', 'heading', 'Track', track === null ? null : degreesText(track), { note: 'true', ...old });
  /** What the sim has at the aircraft, for the weather box of climb and cruise. */
  const here = (): Vital[] => {
    const c = num('temperature');
    return [
      live('windHere', 'Wind here', 'wind', simWind, 'windSpeed', 'The wind the sim has at the aircraft.'),
      live('airHere', 'OAT here', 'thermometer', c === null ? null : [{ text: temperatureWords(c) }], 'temperature', 'The outside air temperature the sim has at the aircraft.'),
    ];
  };
  const arrivalRows = () => {
    planKg('landingFuel', 'Landing fuel', plan?.landingFuelKg);
    tagged('alternate', 'alternate', 'Alternate', plan?.alternate);
    if (planless) { airborne(); flown(); trackRow(); }
  };
  const parkedRows = () => {
    const touch = figures?.touchdown;
    planKg('trip', 'Planned trip fuel', trip);
    row('touchdownWind', 'wind', 'Wind at touchdown', touch?.windFromDeg == null || touch.windSpeedKt == null ? null : `${degreesText(touch.windFromDeg)} ${formatNumber(touch.windSpeedKt)} kt`);
    const { landedAt, onBlocksAt } = figures ?? {};
    row('taxiIn', 'stage-taxi-in', 'Taxi in', !landedAt ? null : onBlocksAt ? lasting(landedAt, onBlocksAt) : leg === 'taxiIn' ? `${running(landedAt)} so far` : null);
    if (planless) flown();
  };

  // The landing report.
  const touched = (key: string, label: string, icon: string, shown: Text[] | null, missing: string): Vital => {
    const touch = figures?.touchdown;
    return shown ? tile(key, label, icon, shown, { source: 'MSFS, recorded by wayPoint at touchdown', age: formatAge(touch!.at, s.now), stale: false, method: TOUCH, footer: TOUCH_FOOT })
      : tile(key, label, icon, null, { ...none(TOUCH), footer: TOUCH_FOOT }, { flag: 'Not recorded', plan: figures && !figures.readable ? "The recorded track was not read." : missing });
  };
  const between = (key: string, label: string, icon: string, a: string | null | undefined, b: string | null | undefined, planA: string | null | undefined, planB: string | null | undefined): Vital => {
    const measure: Measure = { source: 'wayPoint, from the recorded track', stale: false, method: 'The time between the two gates.' };
    const end = b ?? (leg === 'taxiIn' && key === 'blockTime' ? new Date(until).toISOString() : null);
    if (!a || !end) return tile(key, label, icon, null, measure, { flag: 'Not recorded', plan: "wayPoint didn't see both ends of it." });
    return tile(key, label, icon, [{ text: lasting(a, end) }], measure, { words: true, plan: !b ? 'so far' : planA && planB ? `plan ${lasting(planA, planB)}` : undefined });
  };
  const report = (): Vital[] => {
    const touch = figures?.touchdown;
    const times = plan?.times;
    return [
      touched('landingRate', 'Landing rate', 'landing', touch?.rateFpm == null ? null : [{ text: formatNumber(touch.rateFpm), unit: 'ft/min' }], "wayPoint didn't see the sim's touchdown values change."),
      touched('g', 'G at touchdown', 'pulse', touch?.peakG == null ? null : [{ text: touch.peakG.toFixed(2), unit: 'G' }], 'This flight has no G reading.'),
      between('blockTime', 'Block time', 'clock', figures?.offBlocksAt, figures?.onBlocksAt, times?.offBlocks, times?.onBlocks),
      between('airTime', 'Air time', 'timer', figures?.takeOffAt, figures?.landedAt, times?.takeOff, times?.landing),
    ];
  };

  const ias = stale ? null : num('indicatedSpeed');
  // By the level as the page shows it, so a cruise at the limit does not come and go.
  const mach = ias !== null && pressure !== null && Math.round(pressure / 100) >= MACH_FROM ? machText(num('mach')) : null;
  const speed = ias === null ? '' : `Indicated airspeed ${Math.round(ias)} knots${mach === null ? '' : `, Mach ${mach.slice(2).replace(/^\./, '0.')}`}. `;
  const { title, icon } = titles[leg];
  const kept = silent && leg !== 'prepare' && s.recorder.state !== 'failed' && flight?.status === 'open';
  // What stopped the flight says more than anything of the stage.
  const stopped = interrupted ? `This flight was interrupted at ${formatTime(interrupted.at)}.`
    : silent && leg !== 'onStand' ? `${kept ? 'The flight is kept, and ' : ''}wayPoint keeps listening for the sim.` : null;
  const base = { stage, leg, title, icon, say: stopped, warn: null, group: null, also, here: null };
  const ahead = (place?.upcoming ?? []).filter((f) => !topIdents.includes(f.ident));
  const toGoIn = place?.toGoMinutes == null ? undefined : `in ${durationText(place.toGoMinutes * 60000)}`;

  const runwayPicture = (landing: boolean) => {
    const airport = landing ? network?.arrival : network?.departure;
    const at = landing ? arrival : departure;
    const use = runwayOf(airport, !landing, plannedRunway(!landing));
    const told = at?.report && at.report.windKt !== null ? at.report : null;
    const fromDeg = told ? (told.windKt === 0 ? null : told.windFromDeg) : simKt ? simFrom : null;
    const heading = runwayDeg(use.runway);
    const known = heading !== null && fromDeg !== null;
    return {
      view: {
        kind: 'runway' as const, landing, runway: use.runway, outline: use.from !== 'atis', aircraft: landing,
        letter: use.from === 'atis' ? airport?.atis.letter ?? null : null, wind: known ? turn(fromDeg, heading) : null, note: use.note, surface: !!told,
      },
      label: `${landing ? speed : ''}${runwayWords(use, landing, known ? roughly(fromDeg, heading) : null, !told)}`, ias: landing ? ias : null, mach: null, faint: stale,
    };
  };

  switch (leg) {
    case 'prepare': {
      const aircraft = s.sim.state !== 'off' && s.sim.flightLoaded;
      const lines = aircraft ? services(s) : [];
      const busy = lines.some((l) => l.state === 'running' || l.state === 'called');
      const say = flight?.pegasusNotStarted ? flight.pegasusNotStarted : busy ? 'Answer GSX in the sim; wayPoint sends nothing.' : flight?.start?.scenario === 'justFly' ? 'Load any aircraft anywhere.'
        : !aircraft ? 'No aircraft in the sim yet.' : lines.some((l) => l.state === 'notYet') ? 'Call GSX in the sim when you are ready to load.'
          : planless ? null : 'Push back when cleared. wayPoint follows from the aircraft.';
      planKg('trip', 'Trip fuel', trip);
      planKg('landingFuel', 'Landing fuel', plan?.landingFuelKg);
      tagged('alternate', 'alternate', 'Alternate', plan?.alternate);
      tagged('first', 'waypoint', 'First waypoint', first);
      const checks = flight?.checks ?? [];
      const wrong = checks.find((c) => c.state === 'differs');
      if (checks.length) row('checks', 'clipboard', 'Checks', `${checks.filter((c) => c.state === 'matches').length} of ${checks.length} match`, { note: wrong?.note ?? undefined });
      const status = flight?.planRead?.status;
      if (status && status.state !== 'current') row('planStatus', 'route', 'Plan', status.line);
      const warm = degrees(departure);
      return {
        ...base, title: busy ? 'Loading at the stand' : title, say: base.say ?? say,
        values: [
          ...runwayTile(network?.departure, departure, true), surface('Wind', departure, false),
          warm === null ? noReport('temperature', 'Temperature', 'thermometer') : tile('temperature', 'Temperature', 'thermometer', [{ text: warm }], reportMeasure(departure!, 'The temperature'), aged(departure!)),
          qnh(departure),
          ...(plan ? [
            planned('cruiseLevel', 'Cruise level', 'altitude', asText(cruiseFt === null ? null : altitudeText(cruiseFt, cruiseFt)), "The plan's first cruise level."),
            planned('blockFuel', 'Block fuel', 'fuel', weighed(plan.blockFuelKg), "The plan's block fuel."),
          ] : []),
        ],
        group: plan ? `From your flight plan, read ${formatTime(plan.pickedAt)}` : null,
        instrument: {
          view: { kind: 'stand', aircraft, services: lines, parked: false }, ias: null, mach: null, faint: stale,
          label: aircraft ? ['The aircraft at its stand.', ...lines.map((l) => l.spoken), ...(stale && lines.some((l) => l.count && !l.count.planned) ? ['The numbers are the last ones read.'] : [])].join(' ') : 'An empty stand: no aircraft in the sim yet.',
        },
      };
    }
    case 'taxiOut': {
      const code = network?.state === 'unknown' ? null : network?.squawk?.assigned ?? null;
      const sent = network?.squawk?.sent;
      row('taxiTime', 'timer', 'Taxi time', figures?.offBlocksAt ? running(figures.offBlocksAt) : null, old);
      tagged('level', 'altitude', 'Cruise level', level(cruiseFt));
      planKg('tow', 'Take-off fuel', plan?.takeoffFuelKg);
      tagged('first', 'waypoint', 'First waypoint', first);
      const squawk = code ? [tile('squawk', 'Squawk', 'radio', [{ text: code }], {
        source: `${net} data`, age: network?.readAt ? formatAge(network.readAt, s.now) : undefined, stale: false, method: 'The code a controller assigned, and the one the network sees.',
      }, { plan: !sent ? undefined : sent === code ? 'The network sees the same' : `The network sees ${sent}` })] : [];
      return { ...base, values: [...runwayTile(network?.departure, departure, true), qnh(departure), ...squawk, surface('Wind', departure, true), flaps()], instrument: runwayPicture(false) };
    }
    case 'climb': {
      const hereFt = place?.plannedLevelFt ?? null;
      planKg('fuelHere', 'Plan fuel here', place?.planFuelHereKg);
      airborne();
      if (place) row('toGo', 'route', 'To go', `${formatNumber(place.toGoNm)} NM`, { note: toGoIn, ...old });
      else flown();
      trackRow();
      const label = [nowFt === null ? 'Altitude tape without a reading' : `Altitude tape: at ${level(nowFt)}`, hereFt !== null && `the plan has ${level(hereFt)} here`,
        cruiseFt !== null && `the plan's cruise level is ${level(cruiseFt)}`].filter(Boolean).join(', ');
      return {
        ...base, here: here(), values: [altitude({ plan: cruiseFt === null ? undefined : `to ${level(cruiseFt)}` }), rate('Climb rate'), groundSpeed(), aloft(), ...flapsUntilUp(), autopilot()],
        instrument: { view: { kind: 'climb', nowFt, hereFt, topFt: cruiseFt }, label: `${speed}${label}.`, ias, mach, faint: stale },
      };
    }
    case 'cruise': {
      const planFt = place?.plannedLevelFt ?? cruiseFt;
      row('groundSpeed', 'speed', 'Ground speed', gs === null ? null : `${formatNumber(gs)} kt`, old);
      airborne();
      if (!place) flown();
      trackRow();
      const marks = ahead.slice(0, 3).map((f): RouteMark => ({ ident: f.ident, nm: f.distanceNm, minutes: f.minutes }));
      const end = place?.todNm == null ? null : { ident: 'Top of descent', nm: place.todNm, minutes: place.todMinutes };
      const wind = simKt && simFrom !== null && track !== null ? turn(simFrom, track) : null;
      const route = planless ? 'No plan, so no route to draw.' : !place ? unplaced
        : `The route ahead, track up: ${[...marks.map((m, i) => `${m.ident} in ${formatNumber(m.nm)}${i ? '' : ' nautical miles'}`), ...(end ? ['then top of descent'] : [])].join(', ')}.`;
      const toGo = tile('toGo', 'To go', 'route', place && [{ text: formatNumber(place.toGoNm), unit: 'NM' }], {
        source: "Planned route and the sim's position", stale, method: "Computed by wayPoint on the planned route: the distance between the plan's waypoints from where you are.",
      }, place ? { plan: toGoIn, ...(stale && { state: 'stale', flag: staleFlag }) } : { plan: unplaced });
      const landingFuel = plan?.landingFuelKg == null ? undefined : `Landing fuel ${weightText(plan.landingFuelKg, plan.converted)}`;
      // Beside the title until it is passed; what stopped the flight comes first.
      // Without the core nobody sees that a warning has ended.
      const warning = planless || lost ? null : flight?.warning ?? null;
      const warned = warning && marks.length + (end ? 1 : 0) > 0 ? { fromNm: warning.fromNm, toNm: warning.toNm } : null;
      return {
        ...base, here: here(), ...(warning && !base.say && { say: warningSay(warning, gs), warn: warning.kind }),
        values: [
          ...(planless ? [] : [toGo]), altitude({ label: high ? 'Level' : 'Altitude', plan: planFt === null ? undefined : `plan ${level(planFt)}` }),
          ...(planless ? [groundSpeed()] : [planned('fuelHere', 'Plan fuel here', 'fuel', weighed(place?.planFuelHereKg), `The plan's fuel at the last waypoint passed. ${FUEL_UNPROVEN}`, landingFuel)]),
          aloft(), autopilot(),
        ],
        also: planless ? also.filter((r) => r.key !== 'groundSpeed') : also,
        instrument: { view: { kind: 'route', marks, end, wind, warned }, label: `${speed}${warned ? `${warning!.text}. ` : ''}${route}${wind === null ? '' : ` The wind comes ${roughly(simFrom!, track!)}.`}`, ias, mach, faint: stale },
      };
    }
    case 'descent': {
      const hereFt = place?.plannedLevelFt ?? null;
      const off = hereFt === null || nowFt === null ? null : Math.round((nowFt - hereFt) / 100) * 100;
      const side = off === null ? null : Math.abs(off) < 200 ? 'on' : off > 0 ? 'above' : 'below';
      const levels = ahead.flatMap((f) => (f.altitudeFt === null ? [] : [{ ident: f.ident, nm: f.distanceNm, ft: f.altitudeFt }])).slice(0, 2);
      const path = !levels.length ? 'Side view: the plan gives no levels ahead.'
        : `Side view: ${side === null ? "the plan's levels ahead" : `the aircraft is ${side} the plan's levels, which`} go to ${levels.map((l, i) => `${level(l.ft)} at ${l.ident} in ${formatNumber(l.nm)}${i ? '' : ' nautical miles'}`).join(' and ')}.`;
      arrivalRows();
      return {
        ...base,
        values: [
          altitude({ plan: side === null ? undefined : side === 'on' ? 'on the plan' : `${formatNumber(off!)} ft ${side} the plan` }),
          rate('Descent rate', gs === null ? undefined : `Ground speed ${formatNumber(gs)} kt`),
          ...runwayTile(network?.arrival, arrival, false), arrival ? qnh(arrival, true) : aloft(), flaps(), autopilot(),
        ],
        instrument: { view: { kind: 'path', nowFt, levels }, label: `${speed}${path}`, ias, mach, faint: stale },
      };
    }
    case 'approach': {
      // Five times the ground speed is the sink rate of a 3 degree path.
      const three = gs === null || gs < 40 ? undefined : `About ${formatNumber(Math.round(gs / 2) * 10)} for 3 degrees`;
      const going = !moving ? undefined : isLevel ? 'Level' : `${moving.word} ${moving.text} ${moving.unit}`;
      arrivalRows();
      return {
        ...base, values: [altitude({ plan: going, also: three }), groundSpeed(), surface('Surface wind', arrival, true), ...(arrival ? [qnh(arrival)] : []), flaps(), autopilot()],
        instrument: runwayPicture(true),
      };
    }
    case 'taxiIn':
      parkedRows();
      return { ...base, values: [...report(), flaps()], instrument: null };
    case 'onStand': {
      const saved = s.recorder.state !== 'failed' && flight?.endedAt != null && s.recorder.lastSavedAt != null && Date.parse(s.recorder.lastSavedAt) >= Date.parse(flight.endedAt);
      parkedRows();
      return {
        ...base, say: base.say ?? (saved ? 'The flight is saved.' : 'Parked, engines off.'), values: report(),
        instrument: { view: { kind: 'stand', aircraft: true, services: [], parked: true }, label: 'The aircraft parked at its stand.', ias: null, mach: null, faint: false },
      };
    }
    default: {
      const reason = reasonText(s, s.stage.reason ?? 'ambiguous');
      return {
        ...base, say: base.say ?? `${reason[0].toUpperCase()}${reason.slice(1)}.`, instrument: null,
        values: [...(nowFt === null ? [] : [altitude()]), ...(gs === null ? [] : [groundSpeed()]), ...(simWind ? [aloft()] : [])],
      };
    }
  }
}

/** The people online where it matters now: here, next on the route, and at the airport. Null off the network. */
export interface AtcBox { rows: { name: string; note: string | null; frequency: string }[]; empty: string | null; foot: string | null }

export function atcBox(s: Snapshot): AtcBox | null {
  const network = s.flight?.network;
  if (!network) return null;
  const stage = screenStage(s);
  const leg = stage === 'resume' || stage === 'unknown' ? s.stage.id : stage;
  const departing = leg === null || leg === 'prepare' || leg === 'taxiOut';
  const airport = departing ? network.departure : leg === 'climb' ? null : network.arrival;
  const read = network.readAt ? formatTime(network.readAt) : null;
  const net = networkOf(s.flight!.start?.scenario);
  const unread = airport?.icao ? `Who is online at ${airport.icao}: ${net} not read.` : `Who is online: ${net} not read.`;
  if (network.state === 'unknown') return { rows: [], empty: unread, foot: [network.why, read && `Last read ${read}.`, 'wayPoint keeps trying.'].filter(Boolean).join(' ') };
  const rows: AtcBox['rows'] = [];
  // One station is listed once, under what matters most: here, then next, then at the airport.
  const add = (name: string, note: string | null, frequency: string) => {
    if (!rows.some((r) => r.frequency === frequency)) rows.push({ name, note, frequency });
  };
  const atc = s.flight!.atc;
  for (const r of atc?.here.slice(0, 2) ?? []) add(r.name ?? r.callsign, 'likely here', r.frequency);
  for (const r of atc?.next.slice(0, 2) ?? []) {
    add(r.name ?? r.callsign, r.minutes !== null ? `likely next, ${Math.max(1, Math.round(r.minutes))} min` : r.distanceNm !== null ? `likely next, ${formatNumber(r.distanceNm)} NM` : 'likely next', r.frequency);
  }
  for (const o of airport?.online ?? []) add(o.name, departing ? null : 'at destination', o.frequency);
  const empty = rows.length ? null : airport?.online === null ? unread : atc?.state === 'cantTell' ? `Next ATC: not known. ${atc.why ?? ''}`.trim()
    : airport?.icao ? `No ATC online at ${airport.icao}` : 'No ATC online ahead';
  return { rows: rows.slice(0, 6), empty, foot: read && `${net} read ${read}` };
}
