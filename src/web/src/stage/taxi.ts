// The two taxis: to the runway, and from it to the stand, with the landing that is just behind.
import { level as levelText, runwayDeg } from '../openLeg.ts';
import type { Snapshot } from '../state.ts';
import { TOUCH_METHOD } from '../phrases.ts';
import { hasPlan } from '../viewModel.ts';
import { degreesText, durationText, formatAge, formatNumber } from '../wire/format.ts';
import { say } from '../wire/names.ts';
import { live } from '../wire/select.ts';
import { altimeter } from './altimeter.ts';
import { drawingOf } from './drawing.ts';
import { reportLeft, timesFlown } from './ending.ts';
import { gateAt, takeOffAhead, taxiPlace } from './linePlace.ts';
import { onBlocks, timeOf } from './minutes.ts';
import type { StageDrawing } from './model.ts';
import { aboutTime, flaps, from, measured, ofPlan, planFigure, planRow, planWeight, row, runsUntil, simRow, type StageList, type StageRow } from './more.ts';
import { anotherRunway, inUse, runway, runwayAside, usedAt } from './runway.ts';
import { groundSpeed, placedNow, windOnGround, type Page, type StageValue } from './values.ts';

const NO_SPEED = { wire: 'txo.gs', label: 'Ground speed', sign: 'no reading' };
const lasted = (a: string, b: string) => durationText(Date.parse(b) - Date.parse(a));

/** The code a controller gave, and whether the network sees it. Without one its place closes. */
function squawk(s: Snapshot): StageValue | null {
  const code = live.online(s) === 'unknown' ? null : live.squawk(s), sent = live.squawkSent(s), at = live.onlineReadAt(s);
  if (!code) return null;
  const more: StageList = { title: 'Squawk', rows: [
    ...(sent ? [row('more.squawk.sent', 'The network sees', sent === code ? 'the same' : sent)] : []),
    from(say('{network}'), at ? formatAge(at, live.now(s)) : null),
  ] };
  return { wire: 'txo.squawk', label: 'Squawk', figure: code, code: true, ...(sent && sent !== code && { under: { wire: 'more.squawk.sent', text: `sent ${sent}` } }), state: 'ok', more };
}

/** The first point of the route after the take-off, without the plan's tops. */
const firstPoint = (s: Snapshot) => live.planFixes(s)?.find((f) => f.ident !== 'TOC' && f.ident !== 'TOD' && (f.minutesFromTakeOff ?? 0) > 0)?.ident;

/** Where the sim gives nothing now its place closes. */
function takeOffValue(s: Snapshot, page: Page): StageValue | null {
  const next = takeOffAhead(s), plan = live.plan(s)?.times.takeOff;
  if (!next || !plan || placedNow(s, page).state === 'stale') return null;
  return timeOf('txo.toff', 'Take-off', next, plan, { title: 'Take-off', rows: ofPlan(s) });
}

export function taxiOut(s: Snapshot, page: Page): StageDrawing {
  const off = live.figures(s)?.offBlocksAt, { runway: name } = inUse(s, 'from'), plan = live.plan(s), place = taxiPlace(s, page, 'out'), waits = place.at === gateAt.off, ground = live.ground(s), lined = ground?.part === 'linedUp', there = place.at === gateAt.to, rolls = there && !lined;
  const says = rolls ? ['takeoff', 'Take-off roll.'] : lined && usedAt(s, 'from')?.plan ? ['runway', 'Lined up on another runway than planned.'] : lined ? ['takeoff', 'Ready for take-off.'] : ground?.part === 'pushback' ? ['off-blocks', ground.from === 'handling' ? say('{handling} pushes you back.') : 'Pushback.']
    : ['stage-taxi-out', live.afterRejected(s) ? 'Take-off rejected.' : 'Taxi to the runway.'];
  return drawingOf(s, page, {
    says: [{ tone: 'plain', icon: says[0], text: says[1] }], none: NO_SPEED,
    list: { title: 'Taxi out', rows: [
      ...(off ? [simRow(s, page, 'more.taxi', 'Taxi time', durationText(runsUntil(s) - Date.parse(off)))] : []), ...flaps(s, page), ...(name ? [] : runwayAside(s, page, 'from')),
      ...planRow('more.cruise', 'Cruise level', levelText(plan?.initialAltitudeFt)), ...planRow('more.fuel.tow', 'Take-off fuel', planWeight(s, plan?.takeoffFuelKg)), ...planRow('more.first', 'First waypoint', firstPoint(s)),
    ] },
    // In the roll the speed is the large one.
    values: [...(rolls ? [groundSpeed(s, page, 'txo.gs'), runway(s, page)] : [runway(s, page), groundSpeed(s, page, 'txo.gs')]), windOnGround(s, page, 'from'), altimeter(s, page), squawk(s), rolls ? null : takeOffValue(s, page)],
    place, shape: { own: waits ? 'off' : there ? 'to' : 'taxiOut', ground: true, along: runwayDeg(name) },
  });
}

const OTHER = "Your airline's tracker may show a different figure: it measures in its own way.";
/** From where on a landing is hard, and who says so: the G's word goes by it. */
function judgedBy(s: Snapshot): StageRow[] {
  const limit = live.touchdownLimit(s);
  if (!limit) return [];
  const from = `Hard from ${limit.g} G`;
  return [row('more.touch.limit', 'Limit', limit.general ? `${from}, a general limit: wayPoint has no figure for this type.` : `${from}. Source: ${limit.source}, ${limit.quality === 'official' ? 'an official report' : `${limit.quality} quality`}.`)];
}
/** The G leads with its word, and the rate stands beside it. Without a G the rate stands alone, and no word judges it. */
export function touchdown(s: Snapshot, wire: 'txi.land' | 'deb.land' = 'txi.land'): StageValue | null {
  const figures = live.figures(s), t = figures?.touchdown, g = live.touchdownG(s) ?? null, rate = live.touchdownRate(s) ?? null, word = live.touchdownWord(s);
  const wind = t?.windFromDeg == null || t.windSpeedKt == null ? [] : [row('more.touch.wind', 'Wind at touchdown', `${degreesText(t.windFromDeg)}, ${formatNumber(t.windSpeedKt)} kt`)];
  const why = figures && !figures.readable ? "The recorded track was not read." : null;
  const more: StageList = { title: 'Landing', rows: [
    ...(rate === null ? [row('more.why', 'Landing rate, not recorded', why ?? "wayPoint didn't see the sim's touchdown values change.")] : []), ...(g === null ? [row('more.why', 'G, not recorded', why ?? 'This flight has no G reading.')] : []),
    ...(g === null ? [] : judgedBy(s)), ...wind, from('the sim, recorded by wayPoint at touchdown', t ? formatAge(t.at, live.now(s)) : null), measured(TOUCH_METHOD), row('more.method', 'Beside other apps', OTHER),
  ] };
  const base = { wire, label: 'Landing', more } as const, fpm = rate === null ? null : formatNumber(rate);
  if (g !== null) return { ...base, figure: g.toFixed(2), unit: fpm === null ? 'G' : `G, ${fpm} ft/min`, ...(word && { tag: { wire, text: word, muted: false } }), state: 'ok' };
  return fpm === null ? { ...base, figure: null, state: 'sign', sign: 'not recorded' } : { ...base, figure: fpm, unit: 'ft/min', state: 'ok' };
}

/** The sim's figure is not proven to be the aircraft's own (plan.ts), so the plan's stands there and says so. */
function fuelLeft(s: Snapshot): StageValue | null {
  const kg = live.planLandingFuel(s), plan = live.plan(s);
  if ((!plan && !hasPlan(live.start(s)?.scenario)) || live.goingTo(s)) return null;
  const more: StageList = { title: 'Fuel', rows: [...ofPlan(s), measured("The plan's fuel at the landing. The sim's figure may not be the aircraft's own.")] };
  return kg == null ? { wire: 'txi.fuel', label: 'Fuel', figure: null, state: 'sign', sign: 'no reading', more } : { wire: 'txi.fuel', label: 'Fuel, plan', ...planFigure(s, kg), state: 'ok', more };
}

export function taxiIn(s: Snapshot, page: Page): StageDrawing {
  const f = live.figures(s), plan = live.plan(s), until = new Date(runsUntil(s)).toISOString(), trip = plan?.takeoffFuelKg != null && plan.landingFuelKg !== null ? plan.takeoffFuelKg - plan.landingFuelKg : null;
  const { takeOff, landing } = plan?.times ?? {}, flown = live.flown(s), free = !plan || !hasPlan(live.start(s)?.scenario);
  const place = taxiPlace(s, page, 'in'), rolls = place.at === gateAt.ld;
  const asked = !!live.endQuestion(s), times: StageRow[] = asked ? [] : [
    f?.offBlocksAt ? simRow(s, page, 'more.block', 'Block time', `${lasted(f.offBlocksAt, until)} so far`) : row('more.why', 'Block time, not recorded', "wayPoint didn't see both ends of it."),
    f?.takeOffAt && f.landedAt ? row('more.airTime', 'Air time', lasted(f.takeOffAt, f.landedAt)) : row('more.why', 'Air time, not recorded', "wayPoint didn't see both ends of it."),
    ...planRow('more.airTime', 'Air time', takeOff && landing && lasted(takeOff, landing)),
  ];
  const rows: StageRow[] = [
    ...times, ...(f?.landedAt && !asked ? [simRow(s, page, 'more.taxi', 'Taxi time', `${lasted(f.landedAt, until)} so far`)] : []), ...flaps(s, page),
    ...planRow('more.fuel.trip', 'Trip fuel', planWeight(s, trip)), ...(free && flown != null ? [simRow(s, page, 'more.flown', 'Flown', `${formatNumber(flown)} NM`)] : []),
  ];
  const stays = live.staysOpen(s), another = anotherRunway(s, 'to');
  return drawingOf(s, page, {
    says: [stays ? { tone: 'plain', icon: 'stage-on-stand', text: stays } : rolls ? (another ? { tone: 'plain', icon: 'landing', text: another } : null) : { tone: 'plain', icon: 'stage-taxi-in', text: 'Taxi to the stand.', ...(another && { second: another }) }], list: { title: 'Taxi in', rows }, none: NO_SPEED,
    values: asked ? [touchdown(s, 'deb.land'), ...timesFlown(s), reportLeft(s)] : [onBlocks(s, page, { title: 'On blocks', rows: [...ofPlan(s), aboutTime("The time of the landing and the plan's time for the taxi.")] }), groundSpeed(s, page, 'txo.gs'), touchdown(s), fuelLeft(s)],
    place, shape: { own: rolls ? 'ld' : place.at === gateAt.on ? 'on' : 'taxiIn', ground: true, along: runwayDeg(inUse(s, 'to').runway) },
  });
}
