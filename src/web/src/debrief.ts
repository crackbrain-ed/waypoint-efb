// The debrief's words, from the stored flight alone. What can't be told says so.
import type { Measure, Vital } from './flightScreen.ts';
import type { Debrief } from './state.ts';
import { delayText, FUEL_UNPROVEN } from './plan.ts';
import { scenarioName } from './viewModel.ts';
import { altitudeText, angleText, durationText, formatNumber, formatTime, longDate, weightText } from './wire/format.ts';

const METHOD = "Rate, pitch and bank are the sim's own values at main wheel contact. G is the highest the sim reported from just before the contact to 2 seconds after it.";
const FOOTER = "Your airline's tracker may show a different figure: it measures in its own way.";
const UNCHANGED = "wayPoint didn't see the sim's touchdown values change.";
const UNREADABLE = "The recorded track was not read.";
const SOURCE = 'MSFS, recorded by wayPoint at touchdown';

export interface Stop { name: string; icon: string; at: string; plan?: string; delta?: string }
export interface Leg { duration: string; what: string }

export interface DebriefText {
  sub: string;
  times: { stops: Stop[]; legs: Leg[]; measure: Measure };
  touchdown: { sub: string; measure: Measure; vitals: Vital[] };
  profile: { facts: { name: string; at: string | null; small?: string }[]; measure: Measure };
  fuel: { reason: string; measure: Measure; planned: { name: string; value: string | null }[] };
  evening: { line: string; measure: Measure } | null;
}

const between = (from: string | null, to: string | null) => (from && to ? durationText(Math.round((Date.parse(to) - Date.parse(from)) / 60000) * 60000) : null);
const told = (source: string, method: string, age?: string, footer?: string): Measure => ({ source, method, age, footer, stale: false });

export function debriefText(d: Debrief): DebriefText {
  const f = d.figures;
  const block = between(f.offBlocksAt, f.onBlocksAt);
  const plan = d.plan ?? null;
  const minutes = (n: number) => durationText(n * 60000);
  const codes = d.start ? `from ${d.start.from}${d.start.to ? ` to ${d.start.to}` : ''}` : null;
  const sub = [
    d.start ? scenarioName(d.start.scenario) : 'Recorded by itself', codes, longDate(d.startedAt), d.aircraft,
    f.distanceNm === null ? null : `${formatNumber(f.distanceNm)} NM`,
    block ? `block time ${block}` : 'block time not recorded',
    plan?.durations.blockMin == null ? null : `plan ${minutes(plan.durations.blockMin)}`,
  ].filter(Boolean).join(' · ');

  const none = f.readable ? 'Not recorded' : 'Not known';
  const clock = (at: string | null) => (at ? formatTime(at) : none);
  // A time that wasn't recorded says so: the plan's never stands in for it.
  const stop = (name: string, icon: string, at: string | null, planned: string | null | undefined): Stop => ({
    name, icon, at: clock(at), plan: planned ? formatTime(planned) : undefined, delta: at && planned ? delayText(at, planned) : undefined,
  });
  const stops: Stop[] = [
    stop('Off blocks', 'off-blocks', f.offBlocksAt, plan?.times.offBlocks),
    stop('Take-off', 'takeoff', f.takeOffAt, plan?.times.takeOff),
    stop('Landing', 'landing', f.landedAt, plan?.times.landing),
    stop('On blocks', 'stand', f.onBlocksAt, plan?.times.onBlocks),
  ];
  const leg = (what: string, from: string | null, to: string | null, planned: number | null | undefined): Leg =>
    ({ what: planned == null ? what : `${what}, plan ${minutes(planned)}`, duration: between(from, to) ?? none });
  const legs = [
    leg('Taxi out', f.offBlocksAt, f.takeOffAt, plan?.durations.taxiOutMin), leg('Air time', f.takeOffAt, f.landedAt, plan?.durations.airMin),
    leg('Taxi in', f.landedAt, f.onBlocksAt, plan?.durations.taxiInMin),
  ];
  const top = (name: string, at: string | null, planned: string | null | undefined) => {
    const difference = at && planned ? Math.round((Date.parse(at) - Date.parse(planned)) / 60000) : null;
    const how = difference === null ? '' : difference === 0 ? ', as planned' : `, ${Math.abs(difference)} min ${difference > 0 ? 'later' : 'quicker'}`;
    return { name, at: at && formatTime(at), small: planned ? `plan ${formatTime(planned)}${how}` : undefined };
  };
  const level = (feet: number | null | undefined) => {
    const shown = feet == null ? null : altitudeText(feet, feet);
    return shown ? [shown.text, shown.unit].filter(Boolean).join(' ') : null;
  };
  const tops = [top('Top of climb', d.topOfClimbAt, plan?.times.topOfClimb), top('Top of descent', d.topOfDescentAt, plan?.times.topOfDescent)];
  const levels = plan
    ? [{ name: 'Levels', at: level(d.flownLevelFt), small: level(plan.initialAltitudeFt) ? `plan ${level(plan.initialAltitudeFt)}` : undefined }] : [];
  const kg = (name: string, n: number | null) => ({ name, value: n === null ? null : weightText(n, plan?.fuel.converted) });

  const touch = f.touchdown;
  const at = touch ? formatTime(touch.at) : undefined;
  const value = (key: string, label: string, icon: string, n: number | null, shown: (n: number) => Partial<Vital>, method = METHOD): Vital =>
    n === null
      ? {
        key, label, icon, value: null, state: 'unknown', flag: none, plan: f.readable ? UNCHANGED : UNREADABLE,
        measure: told('None', method, 'no reading'),
      }
      : { key, label, icon, value: null, state: 'ok', measure: told(SOURCE, method, at, key === 'landingRate' ? FOOTER : undefined), ...shown(n) };
  const vitals: Vital[] = [
    value('landingRate', 'Landing rate', 'vertical-speed', touch?.rateFpm ?? null, (n) => ({ value: [{ text: formatNumber(n), unit: 'ft/min' }] })),
    touch?.peakG == null
      ? {
        key: 'g', label: 'G at touchdown', icon: 'pulse', value: null, state: 'unknown', flag: none,
        plan: f.readable ? 'This flight has no G reading.' : UNREADABLE, measure: told('None', METHOD, 'no reading'),
      }
      : value('g', 'G at touchdown', 'pulse', touch.peakG, (n) => ({ value: [{ text: n.toFixed(2), unit: 'g' }] })),
    value('pitch', 'Pitch', 'stage-climb', touch?.pitchDeg ?? null, (n) => ({
      value: [{ text: angleText(n), unit: '°' }],
      // The sim counts nose up as negative.
      plan: angleText(n) === '0.0' ? undefined : n < 0 ? 'nose up' : 'nose down',
    })),
    // Which sign is which side is not proven, so no side is named.
    value('bank', 'Bank', 'refresh', touch?.bankDeg ?? null, (n) => ({ value: [{ text: angleText(n), unit: '°' }] })),
  ];

  const evening = d.start && f.offBlocksAt && Date.parse(f.offBlocksAt) >= Date.parse(d.start.at)
    ? {
      line: `${between(d.start.at, f.offBlocksAt)} from Dispatch to off blocks`,
      measure: told('wayPoint', 'From pressing Dispatch to off blocks, the first movement seen.'),
    }
    : null;

  return {
    sub,
    times: { stops, legs, measure: told("wayPoint's recording of the sim", 'From the recorded samples and stages; times are UTC.') },
    touchdown: {
      sub: f.landedAt ? `Landed ${formatTime(f.landedAt)}` : 'Landing time not recorded',
      measure: told(SOURCE, METHOD, at, FOOTER),
      vitals,
    },
    profile: {
      facts: [...tops, ...levels],
      measure: told("wayPoint's recording of the sim",
        'Altitude against time. Top of climb is the first level-off at cruise; top of descent is the start of the final descent.', 'This flight',
        'The lowest 5,000 ft are drawn larger than the rest.'),
    },
    fuel: {
      reason: FUEL_UNPROVEN,
      measure: told('None', 'Fuel by phase is left out: the reading may not be the aircraft\'s own.', 'no reading'),
      planned: plan ? [kg('Block fuel', plan.fuel.blockKg), kg('Trip fuel', plan.fuel.burnKg), kg('Landing fuel', plan.fuel.landingKg)] : [],
    },
    evening,
  };
}
