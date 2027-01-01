// At the stand: how long to off blocks, and what the ground handling loads. wayPoint only watches it, so it stands as values and never as
// something wayPoint does.
import { noOffBlockTime } from '../flightBand.ts';
import { runwayDeg, services, type Service } from '../openLeg.ts';
import type { Snapshot } from '../state.ts';
import { FUEL_UNPROVEN } from '../plan.ts';
import { noseWords } from '../weatherWords.ts';
import { hasPlan } from '../viewModel.ts';
import { degreesText, formatNumber } from '../wire/format.ts';
import { say } from '../wire/names.ts';
import { live } from '../wire/select.ts';
import { drawingOf } from './drawing.ts';
import { beforeOf, readAgain } from './before.ts';
import { AT_STAND } from './linePlace.ts';
import { untilOffBlocks } from './minutes.ts';
import type { StageDrawing } from './model.ts';
import { planFacts } from './planFacts.ts';
import { aboutTime, fromOld, measured, ofPlan, row, saidAbove, simRow, type StageList, type StageRow } from './more.ts';
import { inUse, planTag, reportAt, runway, runwayAside, windAt } from './runway.ts';
import type { StageSentence } from './sentence.ts';
import { throughSays } from './starting.ts';
import { placedNow, reading, type Page, type StageValue } from './values.ts';

const shown = {
  boarding: { wire: 'std.pax', label: 'On board', icon: 'passengers' },
  fuel: { wire: 'std.fuel', label: 'Fuel', icon: 'fuel-truck' },
  cargo: { wire: 'std.cargo', label: 'Cargo', icon: 'briefcase' },
} as const;

/** What explains the figure. The passengers the handling counts need nothing. */
function method(s: Snapshot, id: Service['id'], { now, planned }: NonNullable<Service['count']>): string | null {
  if (id === 'cargo') return 'A percentage: nothing gives the weight.';
  if (id === 'boarding') return planned ? `The plan's passengers.${now === '0' ? '' : ' No count was read.'}` : null;
  return planned ? `The plan's block fuel. ${FUEL_UNPROVEN}` : "The sim's fuel, which rose with the refuelling.";
}

/** Loaded, the fuel is what is on board alone; the plan's stands in its list. */
const saysWhole = ({ id, state }: Pick<Service, 'id' | 'state'>) => !(id === 'fuel' && state === 'done');
/** How much is loaded, of how much; while it runs without a count, its state as a word. */
function service(s: Snapshot, page: Page, { id, state, word, count }: Service): StageValue {
  const drawn = shown[id], good = placedNow(s, page), planned = count?.planned, ofWhole = saysWhole({ id, state }), how = count && method(s, id, count);
  const more: StageList = { title: drawn.label, rows: [
    row(drawn.wire, 'State', word), ...(count?.plan && !ofWhole ? [{ ...row(drawn.wire, 'On the plan', [count.plan, count.unit].filter(Boolean).join(' ')), tag: 'plan' as const }] : []),
    ...(planned ? ofPlan(s) : fromOld(s, id === 'fuel' && count ? 'the sim' : say('{handling}'), good.state === 'stale' ? good.at : null, good.state === 'stale' && !saidAbove(s, page, good.at))), ...(how ? [measured(how)] : []),
  ] };
  if (state === 'cantTell' || (state === 'done' && !count)) return { ...drawn, figure: null, state: 'sign', sign: 'no reading', more };
  if (!count) return { ...drawn, figure: word, ...good, more };
  const unit = [count.plan && ofWhole && `of ${count.plan}`, count.unit].filter(Boolean).join(' '), value = { ...drawn, figure: count.now, ...(unit && { unit }), more };
  if (!planned) return { ...value, ...good };
  return id === 'fuel' ? { ...value, label: 'Fuel, plan', state: 'ok' } : { ...value, tag: planTag('plan', drawn.wire), state: 'ok' };
}

const LATE = "Minutes after the plan's off blocks. A plan time, not a slot.", COUNTDOWN = "Counts down to the plan's off blocks time. It is a plan time, not a slot: nothing happens by itself at zero.";

/** What runs, before the plan's off blocks and after it. */
const running = {
  boarding: ['Boarding.', 'Still boarding.'], fuel: ['Refuelling.', 'Still refuelling.'], cargo: ['Loading cargo.', 'Still loading cargo.'], both: ['Boarding and refuelling.', 'Still boarding and refuelling.'],
} as const;
/** What the handling is at. The ring fills by the passengers, and by the fuel where nobody boards. */
function atWork(all: Service[], late: boolean): StageSentence | null {
  const busy = (['boarding', 'fuel', 'cargo'] as const).flatMap((id) => all.filter((x) => x.id === id && (x.state === 'running' || x.state === 'called')));
  // The cargo is loaded with the boarding.
  const said = busy.filter((x, _, { length }) => x.id !== 'cargo' || length === 1), [first] = said;
  if (!first) return null;
  const [one, other] = said.filter((x) => x.state === 'running'), text = one ? running[other ? 'both' : one.id][late ? 1 : 0] : say('{handling} is called.');
  const { share } = said.find((x) => x.share !== null) ?? {};
  return { tone: 'working', icon: shown[first.id].icon, text, second: say('If {handling} asks, answer it in the sim.'), ...(share != null && { share }) };
}

/** Its pushback before the aircraft moves: it comes after the loading. */
function pushes(s: Snapshot): StageSentence | null {
  const pushback = live.loading(s)?.pushback;
  return pushback ? { tone: 'working', icon: 'off-blocks', text: say(pushback === 'called' ? '{handling} is called for the pushback.' : '{handling} has begun the pushback.'), second: say('If {handling} asks, answer it in the sim.') } : null;
}

/** "Loaded" only where every service was read as done. Late, and with less than that read, the value says all there is. */
function next(s: Snapshot, all: Service[], late: boolean): StageSentence | null {
  const plain = (text: string): StageSentence => ({ tone: 'plain', icon: 'stage-prepare', text });
  if (live.start(s)?.scenario === 'justFly') return plain('Load any aircraft anywhere.');
  if (all.some((x) => x.state === 'notYet')) {
    const call = say('Call {handling} in the sim when you are ready to load.');
    // It is asked only until an engine runs or the aircraft moves: after that its word is an old one.
    return live.loading(s)?.preparing && !live.active(s) ? { ...plain(say('{loading} is preparing.')), second: call } : plain(call);
  }
  if (!live.plan(s) || !hasPlan(live.start(s)?.scenario)) return null;
  return all.length === 3 && all.every((x) => x.state === 'done') ? plain('Loaded. Push back when cleared.') : late ? null : plain('Push back when cleared.');
}

/** The sim's wind at the aircraft, where no report tells the one at the airport. */
function windHere(s: Snapshot, page: Page): StageRow[] {
  const w = windAt(s, page, 'from'), deg = reading(live.windFrom(s), page), kt = reading(live.windSpeed(s), page), report = reportAt(s, 'from'), heading = runwayDeg(inUse(s, 'from').runway);
  if (!deg || !kt || (report && report.windKt !== null)) return [];
  const against = w && heading !== null ? noseWords(w.fromDeg, w.kt, heading) : null;
  return [simRow(s, page, 'more.wind.sim', 'Wind here', [degreesText(deg.n), `${formatNumber(kt.n)} kt`, against].filter(Boolean).join(', '), live.windSpeed(s)), measured('The wind the sim has at the aircraft, not at the ground.', 'How the wind is read')];
}

export function prepare(s: Snapshot, page: Page): StageDrawing {
  const loaded = live.sim(s) !== 'off' && live.simHasFlight(s), all = loaded ? services(s) : [], use = runway(s, page), planned = !!live.plan(s), untimed = planned && !live.planOffBlocks(s), of = (id: Service['id']) => { const x = all.find((y) => y.id === id); return x ? service(s, page, x) : null; };
  // "10 of 120" on the page has the plan's figure already.
  const onTop = new Set(all.flatMap((x) => { const whole = x.count?.planned ? x.count.now : saysWhole(x) && x.count?.plan; return whole ? [[whole, x.count!.unit].filter(Boolean).join(' ')] : []; }));
  const off = untilOffBlocks(s, page, (late) => ({ title: 'Off blocks', rows: [...ofPlan(s), ...(live.showTips(s) === false ? [] : [aboutTime(late ? LATE : COUNTDOWN)])] })), late = !!off?.under;
  const list: StageList = { title: 'On stand', rows: [...(untimed ? [row('more.why', 'Off blocks', noOffBlockTime)] : []), ...(use ? [] : runwayAside(s, page, 'from')), ...windHere(s, page), ...planFacts(s).filter((r) => !(['more.pax', 'more.fuel.block'].includes(r.wire) && onTop.has(r.text)))], ...readAgain(s, page) };
  // While the booking is in question only that stands there: the loading goes on, and its figures come back with the answer.
  const asks = !!live.standing(s)?.asks;
  return drawingOf(s, page, {
    says: [(loaded ? pushes(s) : null) ?? atWork(all, late) ?? (loaded ? next(s, all, late) : { tone: 'plain', icon: 'stage-prepare', text: [throughSays(s), 'No aircraft in the sim yet.'].filter(Boolean).join(' ') })], list, none: { wire: 'std.off', label: 'Off blocks', sign: planned ? 'no time' : 'no plan' },
    values: asks ? [off] : [off, of('boarding'), of('fuel'), of('cargo'), use],
    place: { at: AT_STAND, placed: true, stands: loaded }, shape: { before: beforeOf(s, page), own: 'gateOut', ground: true, along: runwayDeg(inUse(s, 'from').runway) },
  });
}
