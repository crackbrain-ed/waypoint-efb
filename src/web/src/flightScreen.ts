// What each stage of the flight screen shows, from a snapshot alone. A figure that needs a plan's route is left
// out; one that needs a source wayPoint doesn't read yet says so and why.
import { FUEL_UNPROVEN } from './plan.ts';
import type { AirportCard, Briefing } from './network.ts';
import { askQueue } from './asks.ts';
import { planScreen } from './planScreen.ts';
import type { ReadingId } from './reading.ts';
import { runHalted, runSays } from './startRun.ts';
import type { Snapshot, StageId, Value } from './state.ts';
import {
  altitudeText, cantTellReason, degreesText, durationParts, durationText, formatAge, formatNumber, formatTime,
  hasPlan, scenarioName, staleFor, stages, verticalSpeedText, waitingForFlight, reasonText } from './viewModel.ts';

export type ScreenStage = StageId | 'unknown' | 'resume';

/**
 * Waiting Resume, else On stand for a completed flight (it stays after the sim closes), else Prepare for a started
 * flight that has not moved, else the core's stage.
 */
export function screenStage(s: Snapshot): ScreenStage {
  if (s.flight?.interruption?.resumeWaiting) return 'resume';
  if (s.flight?.status === 'completed') return 'onStand';
  if (s.flight?.status === 'open' && s.flight.start && !s.flight.active) return 'prepare';
  return s.stage.id ?? 'unknown';
}

export type Text = { text: string; unit?: string };
export interface Measure { source: string; age?: string; stale: boolean; method: string; footer?: string }
export interface Vital {
  key: string; label: string; icon: string; value: Text[] | null; words?: true;
  state: 'ok' | 'stale' | 'unknown' | 'plan'; flag?: string; also?: string; plan?: string;
  /** What is being read for it just now: the sign stands before its plan line. */
  reading?: ReadingId;
  measure: Measure;
  /** A countdown whose time has passed: drawn amber, with the word late. */
  tone?: 'warning';
}
export interface AlsoRow {
  key: string; icon: string; label: string; value: string; note?: string; state?: 'stale' | 'plan' | 'unknown';
  /** A check: the value is its state word. */
  status?: 'ok' | 'waiting' | 'needs-you';
}
export interface AheadItem { icon: string; name: string; note: string; when?: string; min?: string; /** An ATC row, before the route's own. */ atc?: true }
export type Section =
  | { kind: 'plan'; title: string; check: string | null; warn?: string; facts: { name: string; icon: string; value: string; small?: string }[] }
  | {
    kind: 'differ'; title: string; sides: { label: string; icon: string; code: string; plain?: boolean }[]; line: string;
    actions: { what: 'useAirports' | 'open' | 'filingRead' | 'read'; words: string; disabled?: boolean }[];
  }
  | ({ kind: 'briefing' } & Briefing)
  | {
    kind: 'loading'; title: string;
    items: { name: string; icon: string; tint: string; figure: string; small?: string; progress?: { percent: number; label: string }; note?: string; plan?: boolean }[];
  };
export interface Screen {
  stage: ScreenStage; title: string; vitals: Vital[];
  also: { label: string; rows: AlsoRow[] } | { groups: { title: string; icon: string; rows: AlsoRow[] }[] } | null;
  ahead: string | null; bar: { icon: string; text: string }; more: boolean;
  /** The completed flight is in the file. */
  saved: boolean;
  section?: Section;
  aheadList?: AheadItem[];
  /** How the ATC rows among them are found. */
  atcMeasure?: Measure;
  /** The departure or arrival airport as VATSIM has it. */
  card?: AirportCard;
}

const titles: Record<Exclude<ScreenStage, 'resume'>, string> = {
  prepare: 'Prepare, no plan', taxiOut: 'Taxi out', climb: 'Climbing, no plan', cruise: 'In the air, no plan',
  descent: 'Descent', approach: 'Approach', taxiIn: 'Taxi in', onStand: 'On stand', unknown: 'Stage not known',
};

export const NO_PLAN_AHEAD =
  'No plan, so wayPoint knows no waypoints and no arrival. The line draws itself as you fly.';

const NO_WEATHER = 'wayPoint reads no weather report yet.';
const NO_RUNWAY = "The runway isn't known.";
const TOUCHDOWN_METHOD = "Rate, pitch and bank are the sim's own values at main wheel contact. G is the highest the sim reported from just before the contact to 2 seconds after it.";
const TOUCHDOWN_FOOTER = "Your airline's tracker may show a different figure: it measures in its own way.";
const UNCHANGED = "wayPoint didn't see the sim's touchdown values change.";
const UNREADABLE = "wayPoint can't read the recorded track.";

/** Why a value a flight should have is not there: the line under it says more. */
const recordedOr = (figures: { readable: boolean } | undefined) => ({ flag: figures && !figures.readable ? 'Not known' : 'Not recorded' });
const NO_FUEL = "wayPoint doesn't read fuel yet";

const NONE: ReadonlySet<string> = new Set();

export function flightScreen(s: Snapshot, lost: boolean, dismissed: ReadonlySet<string> = NONE): Screen {
  const stage = screenStage(s);
  const flight = s.flight;
  const figures = flight?.figures;
  const NOT_RECORDED = recordedOr(figures);
  const silent = s.sim.state === 'noData' && !waitingForFlight(s);
  const stale = lost || s.sim.state === 'paused' || silent;
  const staleSeconds = (Date.parse(s.now) - Date.parse(s.sim.since)) / 1000;
  // Running figures stop at the last sample.
  const until = Date.parse((s.sim.state === 'paused' ? s.sim.since : s.sim.lastSampleAt) ?? s.now);
  const staleFlag = lost ? 'Stale' : `Stale, ${staleFor(staleSeconds)}`;

  const value = (key: string): Value => s.values[key] ?? { value: null, state: 'unavailable', at: null, reason: 'notReported' };
  const num = (key: string) => (typeof value(key).value === 'number' ? (value(key).value as number) : null);
  const why = (reason: string | null) => (reason === 'simOff' ? `${reasonText(s, reason)}.` : "The aircraft doesn't report it.");

  const age = (at: string | null | undefined, isStale: boolean): string | undefined => {
    if (!at) return undefined;
    if (lost) return `last read ${formatTime(at)}`;
    return isStale ? `Stale: last read ${formatTime(at)}, ${formatAge(at, s.now)}` : formatAge(at, s.now);
  };

  const unknown = (key: string, label: string, icon: string, reason: string, method: string, more: Partial<Vital> = {}): Vital => ({
    key, label, icon, value: null, state: 'unknown', flag: 'Not known', plan: reason,
    measure: { source: 'None', age: 'no reading', stale: false, method }, ...more,
  });
  /** A value on the screen now; `at` is when it was last read. */
  const live = (
    key: string, label: string, icon: string, shown: Text[], at: string | null, source: string, method: string,
    more: Partial<Vital> = {},
  ): Vital => ({
    key, label, icon, value: shown, state: stale ? 'stale' : 'ok', flag: stale ? staleFlag : undefined,
    measure: { source, age: age(at, stale), stale, method }, ...more,
  });
  /** A finished fact: it never turns stale. */
  const fact = (
    key: string, label: string, icon: string, shown: Text[], at: string, source: string, method: string,
    more: Partial<Vital> = {},
  ): Vital => ({
    key, label, icon, value: shown, state: 'ok', measure: { source, age: formatAge(at, s.now), stale: false, method }, ...more,
  });

  const recorded = 'wayPoint, from the recorded track';
  const unread = (reason: string) => (figures && !figures.readable ? UNREADABLE : reason);

  const altitude = (label: string, icon: string, more: Partial<Vital> = {}): Vital => {
    const pressure = num('pressureAltitude');
    const level = pressure !== null && pressure >= 18000;
    const source = value(level ? 'pressureAltitude' : 'altitude');
    const shown = altitudeText(pressure, num('altitude'));
    const method = level ? 'Pressure altitude, shown as a flight level.' : 'Altitude as the sim reads it, once a second.';
    return shown
      ? live('altitude', label, icon, [shown], source.at, 'MSFS', method, more)
      : unknown('altitude', label, icon, why(source.reason), method);
  };
  const groundSpeed = (): Vital => {
    const speed = num('groundSpeed');
    const method = 'Read from the sim once a second.';
    return speed === null
      ? unknown('groundSpeed', 'Ground speed', 'speed', why(value('groundSpeed').reason), method)
      : live('groundSpeed', 'Ground speed', 'speed', [{ text: formatNumber(speed), unit: 'kt' }], value('groundSpeed').at, 'MSFS', method);
  };
  const wind = (more: Partial<Vital> = {}): Vital => {
    const [from, speed] = [num('windFrom'), num('windSpeed')];
    const method = 'The wind the sim has at the aircraft.';
    return from === null || speed === null
      ? unknown('wind', 'Wind', 'wind', why(value('windFrom').reason), method)
      : live('wind', 'Wind', 'wind', [{ text: degreesText(from), unit: `${formatNumber(speed)} kt` }], value('windSpeed').at,
        'MSFS wind at the aircraft', method, more);
  };
  /** The wind's split needs a runway heading; the wind itself doesn't. */
  const runway = (label: string): Vital => {
    const [from, speed, at] = [num('windFrom'), num('windSpeed'), value('windSpeed').at];
    const method = 'The runway in use is taken from the ATIS.';
    const base = unknown('runway', label, 'runway', 'wayPoint reads no ATIS yet.', method);
    if (from === null || speed === null) return base;
    const when = stale && at ? ` at ${formatTime(at)}` : '';
    return {
      ...base,
      also: `Wind ${degreesText(from)} at ${formatNumber(speed)} kt${when}`,
      measure: { source: 'Runway: none. Wind: MSFS, at the aircraft', age: age(at, stale), stale, method },
    };
  };
  const qnh = () => unknown('qnh', 'QNH', 'gauge', NO_WEATHER, 'Taken from the weather report.');

  const rows: AlsoRow[] = [];
  const row = (key: string, icon: string, label: string, text: string | null, note?: string, isStale = false, at: string | null = null) => {
    if (text === null) return;
    rows.push({ key, icon, label, value: text, note: isStale && at ? `at ${formatTime(at)}` : note, state: isStale ? 'stale' : undefined });
  };
  const liveRow = (key: string, icon: string, label: string, source: string, unit: string) => {
    const n = num(source);
    row(key, icon, label, n === null ? null : `${formatNumber(n)} ${unit}`, undefined, stale, value(source).at);
  };
  /** The sim's fuel is never shown as the aircraft's: without a plan there is nothing to show. */
  const fuelRow = (key: string, label: string) => row(key, 'fuel', label, NO_FUEL);
  const recordingRow = () => row('recording', 'record', 'Recording', flight ? `Since ${formatTime(flight.startedAt)}` : null);

  const lastRead = value('altitude').at ?? s.sim.lastSampleAt;
  const start = flight?.start ?? null;
  const running = (from: string) => until - Date.parse(from);
  const inTheAir = (): Vital => {
    const label = 'In the air';
    const method = 'Time since take-off, up to the last reading.';
    if (!figures?.takeOffAt) return unknown('air', label, 'timer', unread("wayPoint didn't see the take-off."), method, NOT_RECORDED);
    return live('air', label, 'timer', [{ text: durationText(running(figures.takeOffAt)) }], lastRead, recorded, method,
      { words: true, plan: `Take-off ${formatTime(figures.takeOffAt)}${start ? ` from ${start.from}` : ''}.` });
  };
  const flown = (): Vital => {
    const method = 'The distance between the recorded positions, added up.';
    if (figures?.distanceNm == null) return unknown('flown', 'Flown', 'route', unread('wayPoint has no track yet.'), method, NOT_RECORDED);
    return live('flown', 'Flown', 'route', [{ text: formatNumber(figures.distanceNm), unit: 'nm' }], lastRead, recorded, method);
  };
  const trackRows = () => {
    const track = figures?.trackDeg;
    row('track', 'heading', 'Track', track == null ? null : degreesText(track), 'true', stale, s.sim.lastSampleAt);
    recordingRow();
  };

  const saved = stage === 'onStand' && s.recorder.state !== 'failed' && flight?.endedAt != null && s.recorder.lastSavedAt != null
    && Date.parse(s.recorder.lastSavedAt) >= Date.parse(flight.endedAt);
  const vitals: Vital[] = [];
  let groups: Extract<Screen['also'], { groups: unknown }> | null = null;
  let label = 'Also';
  let bar = { icon: 'plane', text: '' };
  const saving = s.recorder.state !== 'failed' && flight != null && flight.status !== 'completed';
  const kept = saving ? 'wayPoint records until you are parked with engines off.' : '';
  /** The airborne bar: a started flight is in the Free flight flow, one that began by itself is in none. */
  // Also without a plan an ask can be open: the programs that didn't start.
  const held = !!flight?.asks?.some((a) => a.state === 'current' || a.state === 'waiting');
  const airborne = { icon: 'plane', text: start?.scenario === 'justFly' && !held ? [`${scenarioName('justFly')} asks nothing of you.`, kept].filter(Boolean).join(' ') : kept || (held ? '' : 'Nothing for you now.') };
  /** A landing rate is the sim's own touchdown value, or nothing. */
  const landingRate = (key: string, label: string): Vital => {
    const touch = figures?.touchdown ?? null;
    if (touch?.rateFpm == null) return unknown(key, label, 'landing', unread(UNCHANGED), TOUCHDOWN_METHOD, {
      ...NOT_RECORDED,
      measure: { source: 'None', age: 'no reading', stale: false, method: TOUCHDOWN_METHOD, footer: TOUCHDOWN_FOOTER },
    });
    const source = 'MSFS, recorded by wayPoint at touchdown';
    return fact(key, label, 'landing', [{ text: formatNumber(touch.rateFpm), unit: 'ft/min' }], touch.at, source, TOUCHDOWN_METHOD, {
      also: `Landed ${formatTime(touch.at)}`,
      measure: { source, age: formatAge(touch.at, s.now), stale: false, method: TOUCHDOWN_METHOD, footer: TOUCHDOWN_FOOTER },
    });
  };
  const touchdownG = (): Vital => {
    const touch = figures?.touchdown ?? null;
    if (touch?.peakG == null) return unknown('g', 'G at touchdown', 'pulse', 'This flight has no G reading.', TOUCHDOWN_METHOD, NOT_RECORDED);
    return fact('g', 'G at touchdown', 'pulse', [{ text: touch.peakG.toFixed(2), unit: 'g' }], touch.at,
      'MSFS, recorded by wayPoint at touchdown', TOUCHDOWN_METHOD);
  };
  const noAsk = (icon: string) => ({
    icon, text: `Nothing for you now.${saving ? ' wayPoint records until you are parked with engines off.' : ''}`,
  });

  switch (stage) {
    case 'prepare': {
      const method = 'Samples are kept from the moment a flight is loaded; a flight that never starts an engine or moves is not kept.';
      const moved = flight?.active ?? false;
      const recording = s.recorder.state === 'failed' || !flight ? 'Not saving' : start && !moved ? 'From engine start' : `Since ${formatTime(flight.startedAt)}`;
      vitals.push(
        live('recording', 'Recording', 'record', [{ text: recording }], lastRead, 'wayPoint', method,
          { words: true, plan: 'Nothing to press. wayPoint sees the engines and the first movement.' }),
        wind(), qnh(),
      );
      const sim = simAsk(s);
      const asking = sim !== null && !dismissed.has(sim.flightId);
      const without: AlsoRow[] = [
        { key: 'plan', icon: 'route', label: 'Plan', value: 'None', note: 'nothing is compared' },
        { key: 'checks', icon: 'clipboard', label: 'Checks', value: 'None' },
        ...(asking || held ? [] : [{ key: 'asks', icon: 'hand', label: 'Asks', value: 'None' }]),
      ];
      const scenario = start ? scenarioName(start.scenario) : '';
      const typed: AlsoRow[] = start ? [
        { key: 'from', icon: 'takeoff', label: 'From', value: start.from },
        { key: 'to', icon: 'landing', label: 'To', value: start.to ?? 'Left empty' },
        { key: 'scenario', icon: 'flows', label: 'Scenario', value: scenario },
        { key: 'start', icon: 'play', label: 'Start', value: formatTime(start.at) },
      ] : [];
      groups = {
        groups: [
          ...(start ? [{ title: 'What you typed', icon: 'pencil', rows: typed }] : []),
          { title: 'Not in this flow', icon: 'info', rows: without },
        ],
      };
      bar = start
        ? { icon: 'plane', text: `${held ? '' : `${scenario} asks nothing of you. `}Load any aircraft anywhere; wayPoint records from engine start.` }
        : noAsk('plane');
      break;
    }
    case 'taxiOut': {
      const off = figures?.offBlocksAt;
      const method = 'Time since off blocks, the first movement seen.';
      vitals.push(
        runway('Runway in use'), qnh(),
        unknown('squawk', 'Squawk', 'radio', "wayPoint doesn't see the network yet.", 'The squawk is what the network sees.'),
        off
          ? live('taxiTime', 'Taxi time', 'timer', durationParts(running(off)), lastRead, recorded, method)
          : unknown('taxiTime', 'Taxi time', 'timer', unread("wayPoint didn't see the aircraft go off blocks."), method, NOT_RECORDED),
      );
      fuelRow('fuel', 'Fuel on board');
      liveRow('taxiSpeed', 'speed', 'Taxi speed', 'groundSpeed', 'kt');
      bar = noAsk('stage-taxi-out');
      break;
    }
    case 'climb':
    case 'cruise':
    case 'descent':
    case 'approach': {
      const vs = num('verticalSpeed');
      const v = vs === null ? null : verticalSpeedText(vs);
      const moving = v !== null && v.word !== 'Level';
      const level = stage === 'cruise' && !moving;
      const line = moving ? `${v.word} ${v.text} ${v.unit}.`
        : level ? (s.stage.since ? `Level since ${formatTime(s.stage.since)}.` : undefined)
          : v ? 'Level.' : undefined;
      const [from, speed, track] = [num('windFrom'), num('windSpeed'), figures?.trackDeg ?? null];
      let split: string | undefined;
      if (stage !== 'climb' && from !== null && speed !== null && track !== null) {
        // Both the sim's wind and the track are true; the heading is magnetic and is not used.
        const against = Math.round(speed * Math.cos(((from - track) * Math.PI) / 180));
        split = against < 0 ? `Tailwind ${-against} kt.` : `${against} kt on the nose.`;
      }
      vitals.push(inTheAir(), altitude(level ? 'Level' : 'Altitude', 'altitude', { plan: line }), groundSpeed(), wind({ plan: split }), flown());
      trackRows();
      bar = airborne;
      break;
    }
    case 'taxiIn': {
      const touch = figures?.touchdown ?? null;
      vitals.push(
        landingRate('landingRate', 'Landing rate'),
        unknown('touchdown', 'Touchdown', 'runway', NO_RUNWAY, 'The point is measured from the runway threshold.'),
        unknown('centreline', 'Centreline', 'heading', NO_RUNWAY, "The offset is measured from the runway's centreline."),
        touchdownG(),
      );
      const { landedAt, takeOffAt } = figures ?? {};
      row('landed', 'landing', 'Landed', landedAt ? formatTime(landedAt) : null);
      row('airTime', 'timer', 'Air time', takeOffAt && landedAt ? durationText(Date.parse(landedAt) - Date.parse(takeOffAt)) : null);
      fuelRow('landingFuel', 'Landing fuel');
      row('taxiIn', 'stage-taxi-in', 'Taxi in', landedAt ? `${durationText(running(landedAt))} so far` : null,
        undefined, stale, s.sim.lastSampleAt);
      row('touchdownWind', 'wind', 'Wind at touchdown',
        touch?.windFromDeg == null || touch.windSpeedKt == null ? null : `${degreesText(touch.windFromDeg)} ${formatNumber(touch.windSpeedKt)} kt`);
      bar = noAsk('stage-taxi-in');
      break;
    }
    case 'onStand': {
      const { offBlocksAt, takeOffAt, landedAt, onBlocksAt } = figures ?? {};
      const onMethod = 'The moment the engines were shut down on stand.';
      const between = (key: string, name: string, icon: string, from: string | null | undefined, to: string | null | undefined, method: string, reason: string) =>
        from && to
          ? fact(key, name, icon, durationParts(Date.parse(to) - Date.parse(from)), to, recorded, method)
          : unknown(key, name, icon, unread(reason), method, NOT_RECORDED);
      vitals.push(
        onBlocksAt
          ? fact('onBlocks', 'On blocks', 'stand', [{ text: formatTime(onBlocksAt) }], onBlocksAt, recorded, onMethod)
          : unknown('onBlocks', 'On blocks', 'stand', unread("wayPoint didn't see the engines shut down on stand."), onMethod, NOT_RECORDED),
        between('blockTime', 'Block time', 'timer', offBlocksAt, onBlocksAt, 'From off blocks to on blocks.', "wayPoint didn't see both ends of it."),
        between('airTime', 'Air time', 'stage-cruise', takeOffAt, landedAt, 'From take-off to landing.', "wayPoint didn't see both ends of it."),
        unknown('fuelUsed', 'Fuel used', 'fuel', unread(FUEL_UNPROVEN), "The sim's fuel is not shown as the aircraft's.", { flag: 'Not read yet' }),
        landingRate('landing', 'Landing'),
      );
      label = 'Since landing';
      row('landed', 'landing', 'Landed', landedAt ? formatTime(landedAt) : null);
      bar = { icon: 'stage-on-stand', text: `Nothing for you now.${saved ? ' The flight is saved.' : ''}` };
      break;
    }
    default: {
      // Unknown, and behind the Resume board.
      vitals.push(unknown('stage', 'Stage', 'unknown', cantTellReason(s), 'The stage is worked out from what the sim reports.'));
      if (altitudeText(num('pressureAltitude'), num('altitude'))) vitals.push(altitude('Altitude', 'altitude'));
      if (num('groundSpeed') !== null) vitals.push(groundSpeed());
      if (num('windFrom') !== null && num('windSpeed') !== null) vitals.push(wind());
      if (num('fuel') !== null) {
        vitals.push(unknown('fuel', 'Fuel on board', 'fuel', FUEL_UNPROVEN, "The sim's fuel is not shown as the aircraft's.", { flag: 'Not read yet' }));
      }
      if (flight) recordingRow();
      bar = { icon: 'plane', text: 'Nothing for you now.' };
    }
  }

  // Nothing on stand is a live value.
  if (silent && stage !== 'onStand') {
    const flightKept = stage !== 'prepare' && saving;
    bar = { icon: 'stale', text: `Nothing to do yet. ${flightKept ? 'The flight is kept, and ' : ''}wayPoint keeps listening for the sim.` };
  }

  // In a critical phase asks that are held wait: "Nothing for you now" would be untrue, so the bar says why it is quiet.
  if (!silent && flight?.quiet && (hasPlan(start?.scenario) || held) && askQueue(s, null).later.length > 0) {
    const text = stage === 'taxiOut' || stage === 'climb' ? 'From the take-off roll to 3,000 ft wayPoint raises nothing.'
      : stage === 'approach' ? 'wayPoint is quiet until you have left the runway.'
        : stage === 'taxiIn' ? kept
          : 'Below 3,000 ft wayPoint raises nothing until you have left the runway.';
    if (text) bar = { icon: bar.icon, text };
  }

  const inFlight = stage === 'climb' || stage === 'cruise' || stage === 'descent' || stage === 'approach';
  const screen: Screen = {
    stage,
    title: stage === 'resume' ? 'Resume the flight' : stage === 'prepare' && start ? `Prepare at ${start.from}, no plan` : titles[stage],
    vitals,
    also: groups ?? (rows.length ? { label, rows } : null),
    ahead: inFlight || stage === 'taxiOut' ? NO_PLAN_AHEAD : null,
    bar,
    more: inFlight,
    saved,
  };
  // The sim being silent says more than anything the plan would put in the bar.
  if (!hasPlan(start?.scenario)) return told(screen, s);
  const sim = simAsk(s);
  const vs = num('verticalSpeed');
  const v = vs === null ? null : verticalSpeedText(vs);
  const rate = v && v.word !== 'Level'
    ? live('verticalSpeed', v.word, 'vertical-speed', [{ text: v.text, unit: v.unit }], value('verticalSpeed').at, 'MSFS',
      'Vertical speed as the sim reads it, once a second.')
    : null;
  return told(planScreen(screen, s, sim && !dismissed.has(sim.flightId) ? sim : null, { lost, silent, stale, flag: staleFlag }, rate), s);
}

/** While the run of starting stands still, "Nothing for you now" would be untrue: the bar says why, and where its button is. */
function told(screen: Screen, s: Snapshot): Screen {
  const run = s.flight?.starting;
  if (screen.stage !== 'prepare' || !run || !runHalted(run)) return screen;
  return { ...screen, bar: { icon: 'needs-you', text: `${runSays(run, s.flight!.start?.scenario)!.line} See Starting your apps.` } };
}

/** Asked while a started flight waits for a sim that isn't running, and the run of starting does not speak for it. */
export function simAsk(s: Snapshot): { flightId: string; title: string } | null {
  const f = s.flight;
  if (!f || f.status !== 'open' || !f.start || f.active || s.sim.state !== 'off' || f.starting?.coversSim) return null;
  return { flightId: f.id, title: `Start ${s.sim.lastName ?? 'MSFS 2024'}` };
}

export const stageSlug = (id: StageId): string | undefined => stages.find((x) => x.id === id)?.icon.slice('stage-'.length);
