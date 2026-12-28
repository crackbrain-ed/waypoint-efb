// The words of the scores, the verdicts, the notes and the first flight. The core decides what is so; the words are
// written here, and every code it can send has some.
import type { Measure } from './flightScreen.ts';
import { level as levelText } from './openLeg.ts';
import type { CheckId, Debrief, Gate, Limits, MissingId, Note, NoteTopic, Part, PartId, Reason, Score } from './state.ts';
import { networkOf } from './viewModel.ts';
import { angleText, durationText, formatNumber, formatTime, windText } from './wire/format.ts';

export const REASON_WORDS: Record<Reason, string> = {
  noRunwayData: 'wayPoint has no runway data.',
  noTouchdown: 'No touchdown was recorded.',
  touchdownUnseen: "wayPoint didn't see the touchdown.",
  notRecorded: 'This flight has no reading of it.',
  neverMoved: "The value never changed all flight, so wayPoint can't trust it.",
  noGlideSlope: 'No glide path signal was received.',
  needleAtStop: 'The glide path or localiser needle was at its stop.',
  gap: 'The recording has a gap.',
  simRate: 'The sim rate was above 1.',
  slew: 'The sim was in slew.',
  beganBelow: 'The approach began below this height.',
  windowShort: 'Too little time between this height and 100 ft.',
  noPlan: 'There is no plan.',
  noPlanTimes: 'The plan has no such time.',
  noPlanWind: 'The plan has no wind.',
  noWind: 'Too little wind was recorded.',
  noTakeOff: 'No take-off was recorded.',
  noTops: "wayPoint doesn't know the top of climb or descent.",
  online: 'Online under ATC, holds, slots and vectors are not yours.',
  noSchedule: 'There is no schedule to be on.',
  noTimes: "The times weren't recorded.",
  goAroundTime: "wayPoint doesn't know when the go-around was.",
  fuelUnproven: "wayPoint can't read fuel yet.",
  unreadable: "wayPoint can't read the recorded track.",
  planUnread: "wayPoint can't read this flight's plan now.",
  noRunwayMatch: "wayPoint can't tell the runway of this landing.",
  noPlaceHere: 'The place is not told on grass, on water or for a helicopter.',
  placeUnsure: "The recording doesn't show it closely enough.",
  runwayUnsure: "wayPoint's data of this runway doesn't fit together.",
  before1016: 'Not counted for flights before 1.0.16.',
  notKept: 'It was not kept with this flight.',
  notRead: "wayPoint couldn't read all of it.",
  notThere: "wayPoint didn't see the whole told stretch flown.",
  otherWay: "The flight didn't follow its plan.",
  sceneryBeside: "The scenery of this runway doesn't fit wayPoint's data.",
};

export const PART_NAMES: Record<PartId, string> = {
  stable: 'Stable at 1,000 ft and 500 ft',
  touchdown: 'Touchdown',
  attitude: 'Pitch and bank',
  aiming: 'Touchdown in the aiming zone',
  centreline: 'Centreline',
  plan: 'Flew the plan',
  airTime: 'Air time against the plan',
  onTime: 'On time',
  fuel: 'Fuel burn against the plan',
};

export const MISSING_WORDS: Record<MissingId, string> = {
  flaps: 'the flaps', gear: 'the gear', path: 'the path', gate1000: 'the approach at 1,000 ft', gate500: 'the approach at 500 ft', g: 'the G', pitch: 'the pitch', bank: 'the bank',
  climb: 'the top of climb', descent: 'the top of descent', levels: 'the levels', offBlocks: 'the time off blocks', onBlocks: 'the time on blocks',
};

/** The touchdown part's rule, and that older flights went over to it. */
const TOUCHDOWN_RULE = (full: number) => `The part Touchdown goes by the G: full marks up to ${full} G, soft and good alike, then evenly down to none at the type's limit. `
  + 'A landing without a G reading is judged by its landing rate against the healthy band. '
  + 'G no longer counts in Pitch and bank, which are half of that part each. '
  + 'Every flight in the logbook is judged this way, so the score of an older one can have changed once.';

/** The two parts for the place on the runway. */
const PLACE_RULE = (p: Limits['place']) => `The touchdown gets full marks from ${formatNumber(p.aimingFullFrom)} to ${formatNumber(p.aimingFullTo)} ft past the threshold, then evenly down to none at ${formatNumber(p.aimingNoneFrom)} and ${formatNumber(p.aimingNoneTo)} ft. `
  + `The centreline gets full marks up to ${p.centrelineFull} ft off it, then evenly down to none at ${p.centrelineNone} ft. `
  + `A place worked out from the recording is about, so each limit then has ${p.aboutAlong} ft of room past the threshold and ${p.aboutAcross} ft beside the centreline. `
  + 'Both count only for flights from 1.0.16 on.';

const NEVER_COMPARED = "Never compared with the airline's points or with other pilots.";

const capital = (text: string) => text.charAt(0).toUpperCase() + text.slice(1);
const list = (words: string[], last = 'and') => (words.length < 2 ? words.join('') : `${words.slice(0, -1).join(', ')} ${last} ${words.at(-1)}`);
/** A reason inside a sentence: "the recording has a gap". */
const inside = (reason: Reason | null) => {
  const words = REASON_WORDS[reason ?? 'notRecorded'].replace(/\.$/, '');
  return words.charAt(0).toLowerCase() + words.slice(1);
};
const value = (d: Debrief, key: string) => d.metrics[key]?.value ?? null;
const count = (n: number) => Math.round(n);

export const ordinal = (n: number) => {
  if (n <= 3) return ['first', 'second', 'third'][n - 1];
  const ending = n % 100 >= 11 && n % 100 <= 13 ? 'th' : (['th', 'st', 'nd', 'rd'][n % 10] ?? 'th');
  return `${n}${ending}`;
};

const gateValue = (d: Debrief, gate: Gate, name: string) => value(d, `gate${gate.feet}.${name}`);
const check = (gate: Gate, id: CheckId) => gate.checks.find((c) => c.id === id)!;
const slowing = (d: Debrief, gate: Gate) => (gateValue(d, gate, 'speedChange') ?? 0) < -(d.limits?.speedChangeKt ?? 0);

/** What a gate that isn't stable failed on: the speed first. */
function fault(d: Debrief, gate: Gate): string {
  const failed = (id: CheckId) => check(gate, id).ok === false;
  if (failed('speed')) return slowing(d, gate) ? 'the speed was still coming back' : 'the speed was not steady';
  if (failed('sink')) return `the sink rate was ${beside(gateValue(d, gate, 'sink')!, d.limits?.sinkFpm ?? 0)} ft/min`;
  if (failed('sinkSteady')) return 'the sink rate was still changing';
  if (failed('flaps') || failed('gear')) return 'the flaps or gear were not set yet';
  const off = (name: string) => Math.abs(gateValue(d, gate, name) ?? 0) > (d.limits?.needleShare ?? 0);
  if (!off('localiser')) return 'the glide path was off';
  return off('glideSlope') ? 'the glide path and localiser were off' : 'the localiser was off';
}

/** A figure beside a limit that it is told against. Where both would read the same and are not, it says on which side it lies. */
export const beside = (value: number, limit: number, text = formatNumber): string => (value !== limit && text(value) === text(limit) ? `just ${Math.abs(value) > Math.abs(limit) ? 'over' : 'under'} ${text(limit)}` : text(value));
/** The points as they are shown. A part that lost a little doesn't read as a full one, nor one that kept a little as none. */
export const pointsText = ({ points, max }: { points: number; max: number }): string => {
  const whole = Math.round(points), short = whole >= max && points < max ? Math.floor(points * 10) / 10 : whole <= 0 && points > 0 ? Math.ceil(points * 10) / 10 : null;
  return short === null ? formatNumber(points) : short.toFixed(1);
};

/** By how much the first thing a gate failed on was over what is allowed. Empty for flaps and gear, which are set or not. */
function over(d: Debrief, gate: Gate): string {
  const failed = (id: CheckId) => check(gate, id).ok === false, at = (name: string) => gateValue(d, gate, name)!, { speedChangeKt, speedSpreadKt, sinkFpm, sinkSpreadFpm, needleShare } = d.limits!;
  if (failed('speed')) return Math.abs(at('speedChange')) > speedChangeKt ? `It changed by ${beside(Math.abs(at('speedChange')), speedChangeKt)} kt, the most is ${speedChangeKt} kt.` : `Its fastest and slowest were ${beside(at('speedSpread'), speedSpreadKt)} kt apart, the most is ${speedSpreadKt} kt.`;
  if (failed('sink')) return `The most is ${formatNumber(sinkFpm)} ft/min.`;
  if (failed('sinkSteady')) return `Its highest and lowest were ${beside(at('sinkSpread'), sinkSpreadFpm)} ft/min apart, the most is ${formatNumber(sinkSpreadFpm)} ft/min.`;
  if (failed('flaps') || failed('gear')) return '';
  const percent = (share: number) => `${Math.round(share * 100)}%`;
  return `The needle was ${beside(Math.max(Math.abs(at('glideSlope')), Math.abs(at('localiser'))), needleShare, percent)} of its way out, the most is ${percent(needleShare)}.`;
}

const feet = (gate: Gate) => `${formatNumber(gate.feet)} ft`;
const untold = (missing: MissingId[]) => (missing.length === 0 ? '' : `wayPoint doesn't know ${list(missing.map((m) => MISSING_WORDS[m]), 'or')}.`);
const sentences = (...parts: string[]) => parts.filter(Boolean).join(' ');

function stable(d: Debrief, part: Part, limits?: true): string {
  const told = d.gates.filter((g) => g.stable !== null);
  const good = told.filter((g) => g.stable).map(feet);
  return sentences(
    good.length > 0 ? `Stable at ${list(good)}.` : '',
    ...told.filter((g) => !g.stable).map((g) => sentences(`At ${feet(g)} ${fault(d, g)}.`, limits ? over(d, g) : '')),
    untold(part.missing),
  );
}

/** By the G and its word, both the core's; a landing without one by its rate. */
function touchdown(d: Debrief, part: Part, limits?: true): string {
  const landed = d.figures.touchdown;
  if (part.missing.includes('g') || !landed?.limit || landed.g === null) {
    const rate = value(d, 'landing.rate')!, { from, to } = d.band!, none = d.limits!.rateNoneFpm;
    return sentences(`${capital(beside(rate, rate < from ? from : rate < (to + none) / 2 ? to : none))} ft/min. Anywhere from ${from} to ${to} ft/min gets full marks${limits && rate > to ? `, from ${none} ft/min there are none` : ''}.`, untold(part.missing));
  }
  const { g, word, limit } = landed, full = `Up to ${d.limits!.gMax} G gets full marks`;
  return sentences(`${g.toFixed(2)} G, ${word}.`, word === 'soft' || word === 'good' ? `${full}, soft and good alike.`
    : `${full}, from ${limit.g} G there are none${limit.general ? ', a general limit: wayPoint has no figure for this type' : ''}.`);
}

function attitude(d: Debrief, part: Part): string {
  const limits = d.limits!;
  const pitch = value(d, 'landing.pitch'), bank = value(d, 'landing.bank');
  const told: { text: string; outside: string | null }[] = [];
  if (pitch !== null) {
    told.push({
      text: `${angleText(pitch)}° nose ${pitch < 0 ? 'down' : 'up'}`,
      outside: pitch < limits.pitchMinDeg ? `under the ${limits.pitchMinDeg}° mark`
        : pitch > limits.pitchMaxDeg ? `over the ${limits.pitchMaxDeg}° mark` : null,
    });
  }
  if (bank !== null) {
    told.push({ text: `${angleText(bank)}° of bank`, outside: Math.abs(bank) > limits.bankMaxDeg ? `over the ${limits.bankMaxDeg}° mark` : null });
  }
  const out = told.filter((t) => t.outside);
  const said = out.length > 0 ? out.map((t) => `${t.text}, ${t.outside}.`).join(' ')
    : `${told.map((t) => t.text).join(', ')}: ${part.missing.length > 0 ? '' : 'all '}inside the limits.`;
  return sentences(said, untold(part.missing));
}

/** Said only of a place the sim gave itself: it is not "about". */
const exact = (d: Debrief) => value(d, 'landing.exact') === 1;
const room = (d: Debrief, feet: number, each?: string | false) => `${each || ''}${exact(d) ? '' : `, ${each ? 'each ' : ''}with ${feet} ft of room because the place is worked out`}`;

/** "about 1,400 ft past the threshold". Null: it can't be told. `limits`: told beside the one that it would read the same as. */
export function placeText(d: Debrief, limits: readonly number[] = []): string | null {
  const point = value(d, 'landing.point');
  if (point === null) return null;
  const near = limits.map((limit) => beside(point, limit)).find((text) => text.startsWith('just '));
  return `${near ?? `${exact(d) ? '' : 'about '}${formatNumber(Math.abs(point))}`} ft ${point < 0 ? 'before' : 'past'} the threshold`;
}

function aiming(d: Debrief, none: boolean): string {
  const { aimingFullFrom, aimingFullTo, aimingNoneFrom, aimingNoneTo, aboutAlong } = d.limits!.place;
  return `${capital(placeText(d, exact(d) ? [aimingNoneFrom, aimingFullFrom, aimingFullTo, aimingNoneTo] : [])!)}. From ${formatNumber(aimingFullFrom)} to ${formatNumber(aimingFullTo)} ft gets full marks${room(d, aboutAlong, none && `, up to ${formatNumber(aimingNoneFrom)} and from ${formatNumber(aimingNoneTo)} ft there are none`)}.`;
}

function centreline(d: Debrief, none: boolean): string {
  const off = value(d, 'landing.centreline')!, { centrelineFull, centrelineNone, aboutAcross } = d.limits!.place;
  const said = off === 0 ? 'on the centreline' : `${Math.abs(off)} ft ${off > 0 ? 'right' : 'left'} of the centreline`;
  return `${capital(`${exact(d) ? '' : 'about '}${said}`)}. Up to ${centrelineFull} ft gets full marks${room(d, aboutAcross, none && `, from ${centrelineNone} ft there are none`)}.`;
}

/** Whole minutes from the plan, for a top counted from take-off. */
function top(d: Debrief, key: string, name: string): string {
  const flown = value(d, key), planned = value(d, `${key}Plan`);
  if (flown === null || planned === null) return '';
  const minutes = Math.floor(Math.abs(flown - planned));
  return minutes === 0 ? `${name} as planned` : `${name} ${minutes} min ${flown > planned ? 'later' : 'quicker'}`;
}

function flewPlan(d: Debrief, part: Part): string {
  const level = value(d, 'flight.level'), planned = value(d, 'flight.levelPlan');
  const levels = level === null || planned === null ? ''
    : Math.abs(level - planned) <= d.limits!.levelFt ? 'Levels as planned.'
      : `${levelText(level)}, planned ${levelText(planned)}.`;
  const tops = [top(d, 'flight.topOfClimb', 'top of climb'), top(d, 'flight.topOfDescent', 'top of descent')].filter(Boolean).join(', ');
  return sentences(levels, tops && `${capital(tops)}, counted from take-off.`, untold(part.missing));
}

/** Tailwind as whole knots, and what to call it. */
const along = (kt: number) => `${kt < 0 ? 'headwind' : 'tailwind'} ${formatNumber(kt)} kt`;

function windAgainstPlan(d: Debrief): string {
  const flown = value(d, 'flight.tailwind'), planned = value(d, 'flight.tailwindPlan');
  if (flown === null || planned === null) return '';
  const more = count(flown) - count(planned);
  if (more === 0) return ', with the wind as planned';
  const what = more > 0 ? 'more tailwind' : flown < 0 ? 'more headwind' : 'less tailwind';
  return `, with ${Math.abs(more)} kt ${what} than the plan`;
}

/** What a time on the page leaves out of the real one. */
function notCounted(d: Debrief): string {
  const around = value(d, 'flight.goAroundTime');
  return around !== null && count(around) > 0 ? `The go-around's ${count(around)} min are not counted.` : '';
}

function airTime(d: Debrief): string {
  const time = value(d, 'flight.airTime'), planned = value(d, 'flight.airTimePlan');
  if (time === null) return '';
  const longer = planned === null ? null : count(time) - count(planned);
  const against = longer === null ? '' : longer === 0 ? ', as planned' : `, ${Math.abs(longer)} min ${longer > 0 ? 'longer' : 'shorter'} than planned`;
  return sentences(`${durationText(time * 60000)}${against}${windAgainstPlan(d)}.`, notCounted(d));
}

function onTime(d: Debrief, part: Part): string {
  const late = (key: string, name: string) => {
    const minutes = value(d, key);
    if (minutes === null) return '';
    const whole = count(minutes);
    return whole === 0 ? `${name} on time` : `${name} ${Math.abs(whole)} min ${whole > 0 ? 'late' : 'early'}`;
  };
  const times = [late('flight.offBlocksLate', 'off blocks'), late('flight.onBlocksLate', 'on blocks')].filter(Boolean).join(', ');
  return sentences(`${capital(times)}.`, untold(part.missing), value(d, 'flight.onBlocksLate') === null ? '' : notCounted(d));
}

/** Why a part has its points. With `limits` one that lost some says from where on it does. */
export function whyOf(d: Debrief, part: Part, limits?: true): string {
  if (part.points === null) return REASON_WORDS[part.reason ?? 'notRecorded'];
  const none = !!limits && part.points < part.max;
  switch (part.id) {
    case 'stable': return stable(d, part, limits);
    case 'touchdown': return touchdown(d, part, limits);
    case 'attitude': return attitude(d, part);
    case 'plan': return flewPlan(d, part);
    case 'airTime': return airTime(d);
    case 'onTime': return onTime(d, part);
    case 'aiming': return aiming(d, none);
    case 'centreline': return centreline(d, none);
    // Never counted by this draft.
    case 'fuel': return '';
  }
}

export interface PartText { name: string; points: string | null; max: number; fill: number; why: string }
export interface Condition { icon: string; text: string }
export interface ScorePanelText {
  title: string;
  icon: string;
  sub: string;
  parts: PartText[];
  /** The number, or the words that stand where it would. */
  number: string;
  of: string | null;
  quiet: boolean;
  from: string;
  label: string;
  cond: Condition[];
  measure: Measure;
}

const goArounds = (d: Debrief) => value(d, 'approach.goArounds') ?? 0;

function conditions(d: Debrief, score: Score): Condition[] {
  const cond: Condition[] = [];
  if (score.id === 'landing') {
    const from = value(d, 'landing.windFrom'), speed = value(d, 'landing.windSpeed');
    if (from !== null && speed !== null) cond.push({ icon: 'wind', text: `Wind ${windText(from, speed)} at touchdown` });
    const around = goArounds(d);
    if (around > 0) cond.push({ icon: 'refresh', text: `${around} go-around${around === 1 ? '' : 's'}, not scored` });
  } else {
    const flown = value(d, 'flight.tailwind'), planned = value(d, 'flight.tailwindPlan');
    if (flown !== null) {
      const plan = planned === null ? ''
        : (planned < 0) === (flown < 0) ? `, plan ${formatNumber(planned)} kt` : `, plan ${along(planned)}`;
      cond.push({ icon: 'wind', text: `${capital(along(flown))}${plan}` });
    }
  }
  return cond;
}

export function scorePanel(d: Debrief, score: Score): ScorePanelText {
  const landing = score.id === 'landing';
  const scored = score.state === 'scored';
  const type = d.type?.name ? `the ${d.type.name}` : 'this type';
  const from = scored
    ? score.counted === score.of ? `from all ${score.of} parts` : `from ${score.counted} of ${score.of} parts`
    : score.state === 'partsOnly' ? `A score starts with your fourth flight on a type. This is your ${ordinal(d.type!.number)} on ${type}.`
      : `None of the ${score.of} parts could be measured.`;
  const sub = !landing ? 'Scored on its own. The landing is not counted again here.'
    : goArounds(d) > 0 ? 'Only the final approach is scored. A go-around never lowers a score.'
      : scored ? 'The parts first, then the number. The softest landing is not the best one.'
        : score.state === 'partsOnly' ? 'The parts that were measured.' : '';
  const at = d.figures.landedAt;
  return {
    title: landing ? 'Landing' : 'Flight',
    icon: landing ? 'landing' : 'route',
    sub,
    parts: score.parts.map((part) => ({
      name: PART_NAMES[part.id],
      points: part.points === null ? null : pointsText({ points: part.points, max: part.max }),
      max: part.max,
      fill: part.points === null ? 0 : (part.points / part.max) * 100,
      why: whyOf(d, part),
    })),
    number: scored ? String(score.number) : score.state === 'partsOnly' ? 'No total yet' : 'No score',
    of: scored ? 'of 100' : null,
    quiet: !scored,
    from,
    label: `wayPoint score · ${score.id}`,
    cond: conditions(d, score),
    measure: {
      source: landing ? "wayPoint's recording of the sim" : "wayPoint's recording of the sim and the plan",
      age: landing && at ? `This flight, ${formatTime(at)}` : 'This flight',
      method: sentences(
        `Method: ${d.method}.`,
        "Parts, each shown with its points; a part that can't be measured is left out and the rest rescaled to 100.",
        landing ? `${d.limits ? `${TOUCHDOWN_RULE(d.limits.gMax)} ${PLACE_RULE(d.limits.place)}` : ''} The healthy band is not widened, because wayPoint doesn't know the gusts.`.trim()
          : 'The landing is scored on its own and not counted again here.',
      ),
      footer: NEVER_COMPARED,
      stale: false,
    },
  };
}

export interface VerdictRow { name: string; text: string; off: boolean }
export interface VerdictText { heading: string; stable: boolean; rows: VerdictRow[] }

const cantTell = (reason: Reason | null) => `Can't tell: ${inside(reason)}`;

function speedRow(d: Debrief, gate: Gate): string {
  const speed = gateValue(d, gate, 'speed');
  const judged = check(gate, 'speed');
  if (speed === null || judged.ok === null) return cantTell(judged.reason);
  const change = gateValue(d, gate, 'speedChange')!, spread = gateValue(d, gate, 'speedSpread')!;
  const kt = `${formatNumber(speed)} kt`;
  if (judged.ok) return `${kt}, steady within ${formatNumber(spread)} kt`;
  if (Math.abs(change) <= d.limits!.speedChangeKt) return `${kt}, not steady: ${formatNumber(spread)} kt between fastest and slowest`;
  return change < 0 ? `${kt}, still slowing: down ${formatNumber(change)} kt` : `${kt}, still speeding up: up ${formatNumber(change)} kt`;
}

function sinkRow(d: Debrief, gate: Gate): string {
  const sink = gateValue(d, gate, 'sink');
  if (sink === null) return cantTell(check(gate, 'sink').reason);
  const steady = check(gate, 'sinkSteady').ok;
  return `${formatNumber(sink)} ft/min${steady === null ? '' : steady ? ', steady' : ', still changing'}`;
}

function configurationRow(gate: Gate): string {
  const flaps = check(gate, 'flaps'), gear = check(gate, 'gear');
  if (flaps.ok === null && gear.ok === null) return cantTell(flaps.reason);
  const flapWords = flaps.ok === null ? 'flaps not known' : flaps.ok ? 'flaps set' : 'flaps not yet set';
  const gearWords = gear.ok === null ? 'gear not known' : gear.ok ? 'gear down' : 'gear not down';
  return capital(`${flapWords}, ${gearWords}`);
}

/** Where the aircraft was against the sim's glide path and localiser at a gate, or null where it can't be told. */
export function pathWords(d: Debrief, gate: Gate): string | null {
  const judged = check(gate, 'path');
  if (judged.ok === null) return null;
  const share = d.limits!.needleShare;
  const slope = gateValue(d, gate, 'glideSlope')!, localiser = gateValue(d, gate, 'localiser')!;
  // A positive glide slope reading means the path is above the aircraft.
  const vertical = Math.abs(slope) <= share ? 'On the glide path' : slope > 0 ? 'Below the glide path' : 'Above the glide path';
  return Math.abs(localiser) <= share ? vertical : `${vertical}, off the localiser`;
}

export const noPath = (reason: Reason | null) => `Against the path: can't tell. ${REASON_WORDS[reason ?? 'notRecorded']}`;

export function verdicts(d: Debrief): VerdictText[] {
  return d.gates.map((gate) => {
    const row = (name: string, text: string, ...ids: CheckId[]): VerdictRow => ({ name, text, off: ids.some((id) => check(gate, id).ok === false) });
    return {
      heading: `${feet(gate)}: ${gate.stable === null ? 'not judged' : gate.stable ? 'stable' : 'not yet stable'}`,
      stable: gate.stable === true,
      rows: [
        row('Speed', speedRow(d, gate), 'speed'),
        row('Sink rate', sinkRow(d, gate), 'sink', 'sinkSteady'),
        row('Configuration', configurationRow(gate), 'flaps', 'gear'),
        row('Path', pathWords(d, gate) ?? noPath(check(gate, 'path').reason), 'path'),
      ],
    };
  });
}

export interface NoteText { kicker: string; icon: string; line: string; history: string | null }

const IN_A_ROW = ['Five', 'Six', 'Seven', 'Eight', 'Nine', 'Ten'];
const TRY_EARLIER = 'Next time, try slowing a little earlier, before the glide path.';

const NOTE_LINES: Record<NoteTopic, (note: Note) => string> = {
  goAround: (n) => sentences(
    'A go-around is a good decision, not a failure.',
    n.values.stable1000 ? `The ${n.values.goArounds > 1 ? 'last' : 'second'} approach was stable at 1,000 ft.` : '',
  ),
  stableBoth: (n) => (n.count === null ? 'Stable at both gates.' : `Stable at both gates again. ${IN_A_ROW[n.count - 5] ?? n.count} in a row now.`),
  inBand: (n) => `A tidy landing at ${formatNumber(n.values.rate)} ft/min, inside the healthy band.`,
  slowEarlier: (n) => `Tonight's approach was ${n.values.steady500 ? 'fast until' : 'still slowing at'} 500 ft. ${TRY_EARLIER}`,
  descentLate: (n) => `Top of descent came ${n.values.minutes} min later than the plan. Next time, try starting down at the planned point.`,
};

function history(n: Note): string | null {
  if (n.topic === 'inBand' && n.history === 'streak') return `That is ${n.count} landings in a row inside your healthy band.`;
  if (n.topic === 'inBand' && n.history === 'allRecent') return `Your last ${n.count} landings were all inside your healthy band.`;
  if (n.topic !== 'slowEarlier') return null;
  if (n.history === 'firstFlight') return "From tonight's approach alone: there is no history to compare with yet.";
  if (n.history === 'tonightOnly') return "From tonight's approach alone.";
  return n.history === 'lastFive' ? `You were stable by 1,000 ft on ${n.count} of your last ${n.ofLast} approaches.` : null;
}

export const noteText = (note: Note): NoteText => ({
  kicker: note.kind === 'good' ? 'Went well' : 'One thing to try',
  icon: note.kind === 'good' ? 'star' : 'target',
  line: NOTE_LINES[note.topic](note),
  history: history(note),
});

/** The line under the landing rate. It is about the rate and its band: soft, good, firm and hard are the words of a G, and no landing gets one of them here. */
export function touchdownSay(d: Debrief): { strong: string; rest: string } | null {
  // The metric, not the figure: the figure stays on the page where the landing can't be judged.
  const measured = value(d, 'landing.rate');
  if (measured === null || !d.band) return null;
  // As it is shown: the words and the figure beside them must agree.
  const rate = count(measured);
  const band = `${d.band.from} to ${d.band.to} ft/min`;
  if (rate > d.band.to) return { strong: 'Above the healthy band', rest: ` of ${band}.` };
  if (rate < d.band.from) return { strong: 'Softer than the healthy band', rest: ` of ${band}. Softer is not better.` };
  // A landing that is firm or hard by its G is not called fine by its rate.
  const word = d.figures.touchdown?.word, fine = word !== 'firm' && word !== 'hard';
  return { strong: 'Inside the healthy band', rest: `, ${band}.${fine ? ' Anywhere in the band is fine; softer is not better.' : ''}` };
}

export interface Milestone { icon: string; tint?: string; name: string; when: string; next?: boolean }

/** The first flight ever: only what is proven is a milestone. */
export function firstFlight(d: Debrief): { sub: string; lines: Milestone[] } | null {
  if (!d.first) return null;
  const { offBlocksAt, onBlocksAt, landedAt } = d.figures;
  const block = offBlocksAt && onBlocksAt ? `, ${durationText(Date.parse(onBlocksAt) - Date.parse(offBlocksAt))} block` : '';
  const lines: Milestone[] = [{ icon: 'logbook', tint: 'azure', name: 'First flight in your logbook', when: `Tonight${block}` }];
  if (d.first.landedAt && landedAt) {
    lines.push({ icon: 'landing', tint: 'teal', name: `First landing at ${d.first.landedAt}`, when: formatTime(landedAt) });
  }
  const type = d.type?.name ? `the ${d.type.name}` : 'this type';
  lines.push({ icon: 'plane', tint: 'sand', name: `First flight on ${type}`, when: d.first.registration ?? 'Tonight' });
  if (d.first.connected) {
    const callsign = d.plan?.callsign;
    lines.push({ icon: 'globe', tint: 'indigo', name: `First flight on ${networkOf(d.start?.scenario)} with wayPoint`, when: callsign ? `As ${callsign}` : 'Tonight' });
  }
  lines.push({ icon: 'insights', name: 'Trends after 5 flights', when: 'Your notes then compare with your own flights', next: true });
  return { sub: sentences(d.plan ? 'Tonight is compared with the plan.' : '', 'Your own history starts here.'), lines };
}
