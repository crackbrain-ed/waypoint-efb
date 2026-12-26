// The Dispatch ticket: its steps in a row, and the open one with its values, what happens now and what comes next. From a
// snapshot and the queue of asks alone. Nothing is told before it is known. Pure.
import { askPlace } from './askPlace.ts';
import type { AskItem, AskQueueView } from './asks.ts';
import { askWorks, runRows, type RunRow } from './dispatchRun.ts';
import type { Measure, Text, Vital } from './flightScreen.ts';
import { chainProgress, dispatching, passShown, type ChainId } from './flyModel.ts';
import { atcBox, openLeg } from './openLeg.ts';
import { readingWords } from './reading.ts';
import { runHalted } from './startRun.ts';
import type { FlightValue, Snapshot } from './state.ts';
import { isAirline, isOnline, networkOf } from './viewModel.ts';
import { altitudeText, durationText, formatNumber, formatTime } from './wire/format.ts';

const before: ChainId[] = ['book', 'plan', 'file', 'start'];
const open = (a: { state: string } | undefined) => a?.state === 'current' || a?.state === 'waiting';

/**
 * The ticket is the page until its steps are through. Connecting comes after the loading: where wayPoint sees GSX at it, the
 * pass at the stand is up by then and stays, and the connection is a card there.
 */
export function ticketShown(s: Snapshot | null): s is Snapshot {
  if (!passShown(s)) return false;
  if (dispatching(s)) return true;
  const { asks = [], loading } = s!.flight!;
  const ask = (id: string) => asks.find((a) => a.id === id);
  if (ask('loadAtOrigin') && open(ask('loadAtOrigin'))) return true;
  // The sim that only fell silent has not gone back to not started.
  const left = chainProgress(s!, '').some((c) => before.includes(c.id) && c.state !== 'done' && c.state !== 'off' && !(c.id === 'start' && c.state === 'waiting' && s!.sim.state !== 'off'));
  return left || (open(ask('connect')) && !loading);
}

export interface TicketStepView {
  id: ChainId; name: string; number: number; icon: string;
  state: 'done' | 'todo' | 'open';
  /** One fact of a step that is through. */
  fact: string | null;
  /** It waits for the pilot behind the open one: a press brings its ask forward. */
  needs: AskItem | null;
}
export interface OpenStep {
  id: ChainId; number: number; of: number; icon: string;
  title: string; now: string; next: string; reads: boolean;
  tone: 'failed' | 'needs-you' | null;
  values: Vital[]; group: string | null;
  /** What the plan would bring: named, not shown. */
  waits: string[];
  ask: AskItem | null;
}
export interface TicketView { steps: TicketStepView[]; open: OpenStep; done: string }

const icons: Record<ChainId, string> = { book: 'ticket', plan: 'file', file: 'globe', start: 'app', connect: 'globe', record: 'record' };
const titles = (net: string): Record<ChainId, string> => ({
  book: 'Booking on vAMSYS', plan: 'Making the plan', file: `Filing on ${net}`, start: 'Starting your apps', connect: `Connecting to ${net}`, record: 'Tracking the flight',
});
/** A step at work with no ask of its own. */
const nows = (net: string): Record<ChainId, string> => ({
  book: 'wayPoint is booking your flight on vAMSYS. Nothing to press.', plan: 'wayPoint is getting your plan. Nothing to press.',
  file: `wayPoint is filing your plan on ${net}. Nothing to press.`, start: 'Your apps start in their order. Nothing to press.',
  connect: `wayPoint is connecting vPilot to ${net}. Nothing to press.`, record: 'wayPoint tracks the flight by itself.',
});
const waits = ['Cruise level', 'Block and trip fuel', 'Alternate', 'Passengers', 'Runway'];

const level = (ft: number | null | undefined) => {
  const t = ft == null ? null : altitudeText(ft, ft);
  return t && [t.text, t.unit].filter(Boolean).join(' ');
};
const asText = (t: { text: string; unit: string } | null): Text[] | null => t && [{ text: t.text, unit: t.unit || undefined }];
/** "2 h 09" and its unit. */
const lasting = (from: string, to: string): Text[] => {
  const words = durationText(Date.parse(to) - Date.parse(from));
  const at = words.lastIndexOf(' ');
  return [{ text: words.slice(0, at), unit: words.slice(at + 1) }];
};
const isTime = (v: string | null | undefined): v is string => !!v && /^\d{4}-\d\d-\d\dT/.test(v);

/** "Booked, planned and filed. " of the steps that are through. */
const did: Partial<Record<ChainId, string>> = { book: 'booked', plan: 'planned', file: 'filed' };
function doneWords(ids: ChainId[]): string {
  const said = ids.map((id) => did[id]).filter((v): v is string => !!v);
  const words = said.length > 1 ? `${said.slice(0, -1).join(', ')} and ${said.at(-1)}` : said[0];
  return words ? `${words[0].toUpperCase()}${words.slice(1)}.` : '';
}

export function ticketView(s: Snapshot, queue: AskQueueView, front: string | null): TicketView {
  const flight = s.flight!;
  const { plan, values, starting: run, network, asks = [] } = flight;
  const scenario = flight.start?.scenario;
  const online = isOnline(scenario);
  const net = networkOf(scenario);
  const rows = runRows(s, queue, front).rows.filter((r) => before.includes(r.key as ChainId) || r.key === 'connect' || r.key === 'record') as (RunRow & { key: ChainId })[];
  const placed = queue.current ? askPlace(queue.current, scenario, true) : null;
  const at = placed?.at === 'step' ? placed.step : null;
  const unfinished = rows.filter((r) => r.state !== 'done' && r.state !== 'off');
  const now = rows.find((r) => r.key === at) ?? rows.find((r) => r.open) ?? unfinished.find((r) => r.state !== 'waiting') ?? unfinished[0] ?? rows.at(-1)!;
  const item = at === now.key ? queue.current : now.item;

  const callsign = values?.callsign?.value ?? plan?.callsign ?? null;
  const times = plan?.times;
  const tile = (key: string, label: string, icon: string, value: Text[] | null, measure: Measure, more: Partial<Vital> = {}): Vital => ({
    key, label, icon, value, state: value ? 'ok' : 'unknown', flag: value ? undefined : 'Not known', measure, ...more,
  });
  const fromPlan = (method: string): Measure => ({ source: 'SimBrief plan', age: plan ? `Plan read ${formatTime(plan.pickedAt)}` : undefined, stale: false, method: plan?.converted ? `${method} Weights converted from pounds.` : method });
  /** A value Dispatch passes on, with where it came from; left out while nobody named it. */
  const passed = (key: string, label: string, icon: string, v: FlightValue | undefined, shown: string | null, line?: string): Vital[] => (!v?.value || !shown ? [] : [tile(key, label, icon, [{ text: shown }], {
    source: { plan: 'SimBrief plan', booking: 'vAMSYS booking', sim: 'MSFS', pilot: 'Your choice on Fly' }[v.source ?? 'pilot'], stale: false, method: 'As Dispatch passes it on.',
  }, { words: true, plan: line })]);
  const away = (iso: string) => {
    const ms = Date.parse(iso) - Date.parse(s.now);
    return ms >= 60000 ? `in ${durationText(ms)}` : undefined;
  };

  const trip = plan?.takeoffFuelKg != null && plan.landingFuelKg !== null ? plan.takeoffFuelKg - plan.landingFuelKg : null;
  const cruise = plan?.initialAltitudeFt ?? null;
  const stand = openLeg(s, false);
  const ofStand = (key: string) => stand.values.filter((v) => v.key === key);
  const opened = (): { values: Vital[]; group?: string | null; next: string } => {
    switch (now.key) {
      case 'book': {
        const off = values?.departureTime;
        const clock = isTime(off?.value) ? formatTime(off.value) : off?.value ?? null;
        const reg = values?.registration?.value, type = values?.aircraftType?.value;
        return {
          values: [
            ...passed('departure', 'Departure', 'off-blocks', off, clock, isTime(off?.value) ? away(off.value) : undefined),
            ...passed('aircraft', 'Aircraft', 'plane', type ? values?.aircraftType : values?.registration, type ?? reg ?? null, type ? reg ?? undefined : undefined),
            tile('network', 'Network', 'globe', [{ text: online ? net : 'Offline' }], { source: 'Your choice on Fly', stale: false, method: 'As Dispatch passes it on.' }, { words: true, plan: online ? 'The plan will be filed' : 'Nothing is filed' }),
          ], next: 'The plan. It brings the cruise level, the fuel and the runway.',
        };
      }
      case 'plan': {
        const next = online ? `Filing on ${net}, with this level and route.` : 'Your apps start.';
        // Before it is read: what Dispatch hands to SimBrief for it.
        if (!plan) {
          const off = values?.departureTime, type = values?.aircraftType?.value, reg = values?.registration?.value;
          const own = values?.callsign?.value ?? null;
          return {
            values: [
              ...passed('departure', 'Departure', 'off-blocks', off, isTime(off?.value) ? formatTime(off.value) : off?.value ?? null, isTime(off?.value) ? away(off.value) : undefined),
              ...passed('aircraft', 'Aircraft', 'plane', type ? values?.aircraftType : values?.registration, type ?? reg ?? null, type ? reg ?? undefined : undefined),
              ...passed('callsign', 'Callsign', 'id-card', values?.callsign, own),
              ...(flight.simBriefProfile ? [tile('profile', 'Profile', 'clipboard', [{ text: flight.simBriefProfile }], { source: 'SimBrief', stale: false, method: 'The aircraft profile SimBrief plans with.' }, { words: true })] : []),
            ], next,
          };
        }
        return {
          values: [
            tile('cruiseLevel', 'Cruise level', 'altitude', cruise === null ? null : asText(altitudeText(cruise, cruise)), fromPlan("The plan's first cruise level.")),
            tile('blockFuel', 'Block fuel', 'fuel', plan.blockFuelKg === null ? null : [{ text: formatNumber(plan.blockFuelKg), unit: 'kg' }], fromPlan("The plan's block fuel."), { plan: trip === null ? undefined : `Trip ${formatNumber(trip)} kg` }),
            tile('flightTime', 'Flight time', 'timer', times?.takeOff && times.landing ? lasting(times.takeOff, times.landing) : null, fromPlan('From take-off to landing in the plan.'), { plan: plan.alternate ? `Alternate ${plan.alternate}` : undefined }),
            ...ofStand('runway'),
          ], group: stand.group, next,
        };
      }
      case 'file': {
        const fixes = plan?.fixes.filter((f) => f.ident !== 'TOC' && f.ident !== 'TOD') ?? [];
        const filing = network?.filing;
        const differs = filing?.differences ?? [];
        return {
          values: [
            ...(callsign ? [tile('callsign', 'Callsign', 'id-card', [{ text: callsign }], fromPlan('The callsign the plan is filed with.'))] : []),
            ...(cruise === null ? [] : [tile('cruiseLevel', 'Level', 'altitude', asText(altitudeText(cruise, cruise)), fromPlan("The plan's first cruise level."))]),
            ...(fixes.length ? [tile('route', 'Route', 'route', [{ text: fixes.length > 1 ? `${fixes[0].ident} … ${fixes.at(-1)!.ident}` : fixes[0].ident }], fromPlan("The first and the last waypoint of the plan's route."), { words: true, plan: `${fixes.length} ${fixes.length === 1 ? 'waypoint' : 'waypoints'}, plan` })] : []),
            ...(filing?.same || differs.length ? [tile('check', 'Plan check', filing!.same ? 'clipboard' : 'mismatch', [{ text: filing!.same ? 'The same' : 'Differs' }], { source: `${net} data`, stale: false, method: 'The filed flight plan against the plan.' }, {
              words: true, plan: differs[0] ? `Filed ${differs[0].filed}, plan ${differs[0].planned}` : undefined,
            })] : []),
          ], next: 'Your apps start.',
        };
      }
      case 'start': {
        const off = times?.offBlocks;
        const left = off ? Math.round((Date.parse(off) - Date.parse(s.now)) / 60000) : null;
        return {
          values: [
            ...(run && run.of > 0 ? [tile('running', 'Running', 'app', [{ text: String(run.up), unit: `of ${run.of}` }], { source: 'Windows, seen by wayPoint', stale: false, method: 'How many of your apps were seen running.' })] : []),
            ...(off && left !== null ? [tile('offBlocks', 'Off blocks', 'off-blocks', left > 0 && left < 100 ? [{ text: String(left), unit: 'min' }] : [{ text: formatTime(off) }], fromPlan("The plan's off-blocks time."), left > 0 && left < 100 ? { plan: `${formatTime(off)}, plan` } : { state: 'plan', flag: 'plan' })] : []),
          ], next: online ? `Connecting to ${net}${callsign ? ` as ${callsign}` : ''}.` : 'The flight opens, at the stand.',
        };
      }
      case 'connect': {
        const atc = atcBox(s);
        const icao = network?.departure.icao;
        return {
          values: [
            ...(callsign ? [tile('callsign', 'Callsign', 'id-card', [{ text: callsign }], fromPlan('The callsign vPilot connects with.'))] : []),
            ...ofStand('runway'), ...ofStand('qnh').map((v): Vital => ({ ...v, plan: v.value ? v.measure.source.split(' · ')[0] : v.plan })),
            ...(atc && icao && network!.departure.online !== null ? [tile('atc', `ATC at ${icao}`, 'headset', [{ text: network!.departure.online.length ? `${network!.departure.online.length} online` : 'Nobody' }], { source: `${net} data`, stale: false, method: 'Who is online at the airport now.' }, { words: true, plan: atc.foot?.split(',')[0] })] : []),
          ], next: 'The flight opens, at the stand.',
        };
      }
      default: return { values: [], next: 'The flight opens, at the stand.' };
    }
  };
  const { values: shown, group = null, next } = opened();

  const ask = item?.ask ?? null;
  const reading = flight.planRead?.state === 'checking' && (now.key === 'plan' || ask?.id === 'makePlan');
  const unread = now.key === 'plan' && !plan && flight.planRead?.state === 'failed' && !reading;
  const failed = now.tone === 'failed' || unread;
  // A countdown and a limit are wayPoint's own turn.
  const works = !item || (!!ask && (askWorks(ask) || !!ask.countdown || ask.window === 'limited'));
  const halted = now.key === 'start' && runHalted(run);
  const tone = failed ? 'failed' : !works || now.state === 'needs' || halted ? 'needs-you' : null;

  const facts = (id: ChainId): string | null => {
    const off = values?.departureTime?.value;
    const filing = asks.find((a) => a.id === 'submitFiling');
    switch (id) {
      case 'book': return isTime(off) ? formatTime(off) : null;
      case 'plan': return plan ? [level(cruise), plan.blockFuelKg === null ? null : `${formatNumber(plan.blockFuelKg)} kg`].filter(Boolean).join(' · ') || 'Plan read' : null;
      case 'file': return network?.filing.filedAt ? `Filed ${formatTime(network.filing.filedAt)}` : filing?.state === 'skipped' ? null : 'Filed';
      case 'start': return run ? (run.up ? `${run.up} running` : null) : 'Sim running';
      case 'connect': return 'Connected';
      case 'record': return 'Tracking';
    }
  };
  const done = rows.filter((r) => r.state === 'done' && r !== now);
  return {
    steps: rows.map((r, i): TicketStepView => ({
      id: r.key, name: r.title, number: i + 1, icon: icons[r.key],
      state: r === now ? 'open' : r.state === 'done' || r.state === 'off' ? 'done' : 'todo',
      fact: r.state === 'off' ? 'Skipped' : r.state === 'done' ? facts(r.key) : null,
      needs: r !== now && r.state === 'needs' ? r.item : null,
    })),
    open: {
      id: now.key, number: rows.indexOf(now) + 1, of: rows.length, icon: failed ? 'failed' : icons[now.key],
      title: unread ? 'The plan could not be read' : item && !works ? item.title : now.key === 'plan' && plan ? 'The plan is read' : titles(net)[now.key],
      now: reading ? readingWords('plan') : unread ? [flight.planRead!.message && `${flight.planRead!.message.replace(/\.$/, '')}.`, isAirline(scenario) && done.some((r) => r.key === 'book') ? 'Your booking is kept.' : null].filter(Boolean).join(' ') : nows(net)[now.key],
      reads: reading, next: unread ? 'Nothing until the plan is read.' : next, tone, values: shown, group, waits: unread ? waits : [], ask: item,
    },
    done: doneWords(done.map((r) => r.key)),
  };
}
