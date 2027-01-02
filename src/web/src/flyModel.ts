// Fly as a boarding pass: the words of the list's rows, the aircraft list, the chain of what Dispatch does and how far
// it has got. Pure: the screen holds only what was picked and typed.
import { AIRLINE_CHANGED, readingWords } from './reading.ts';
import type { AirlineChoice, AirlineIdentity, AirlinesWhy, FleetRow, FlightRow, MadePlan, OfferedAircraft, PlanAsk, Snapshot } from './state.ts';
import { readTime } from './events.ts';
import { clock } from './startFields.ts';
import { isAirline, isOnline, hasPlan, nameOf, networkOf, simComing, type ScenarioId } from './viewModel.ts';
import { shortDate } from './wire/format.ts';
import { doneWords, heldWords, missingWords, runHalted, runShort, runShown } from './startRun.ts';

/** "2 h 09" from minutes; null stays null. */
export function hoursWords(minutes: number | null | undefined): string | null {
  if (minutes === null || minutes === undefined || !Number.isFinite(minutes) || minutes < 0) return null;
  const m = Math.round(minutes);
  return `${Math.floor(m / 60)} h ${String(m % 60).padStart(2, '0')}`;
}

/**
 * The airport the aircraft stands at in MSFS, while that is really known: the sim is linked, a flight is loaded in it and it
 * is not in its menu. Null in every other case.
 */
export function simAirport(snapshot: Snapshot): string | null {
  return simTells(snapshot) && snapshot.offer?.from?.source === 'sim' ? snapshot.offer.from.icao : null;
}

/** MSFS is linked, a flight is loaded in it and it is not in its menu: only then does it say where the aircraft is. */
export const simTells = ({ sim }: Snapshot) => (sim.state === 'running' || sim.state === 'paused') && sim.flightLoaded && !sim.mainMenu;

/** Every airport near the aircraft in MSFS, while that is really known; empty in every other case. Several are not guessed between. */
export const simNear = (snapshot: Snapshot): string[] => (simTells(snapshot) ? snapshot.offer?.near ?? [] : []);

/** When the airline's site was read, and that it may be old after half a day. */
export function readWords(readAt: string, now: string): { words: string; old: boolean } {
  const hours = (Date.parse(now) - Date.parse(readAt)) / 3_600_000;
  if (hours < 12) return { words: `read ${readTime(readAt, now)}`, old: false };
  const days = Math.floor(hours / 24);
  return { words: `read ${days ? `${days} ${days === 1 ? 'day' : 'days'}` : `${Math.floor(hours)} h`} ago, may be old`, old: true };
}

/** "Your airport in vAMSYS, read 19 Dec 08:10Z". */
export const airportSays = (at: string) => `Your airport in vAMSYS, read ${shortDate(at)} ${clock(at)}Z`;

/** Where From comes from, for the airline. Kept flights don't say where the airline has the pilot now. */
export const airlineFrom = (name: string, read: boolean, kept: string | null, airport: { icao: string; at: string } | null) =>
  (read ? `where ${name} has you` : airport && (!kept || airport.icao === kept) ? airportSays(airport.at) : null);

/** Whose the flights of a list are. The airline of now can be known before the kept list of another one is gone. */
export const listedBy = (view: { kept?: boolean; keptAirline?: string } | null | undefined, identity: AirlineIdentity | null | undefined) => (view?.kept ? view.keptAirline : null) ?? identity?.name ?? null;

/** The airline's name as it is shown: never a guess. */
export const airlineName = (identity: AirlineIdentity | null | undefined) => identity?.name ?? 'your airline';

/** The name of one row: its own operator first, else the airline the pilot flies for. */
export const rowAirline = (row: FlightRow, identity: AirlineIdentity | null | undefined) => row.operator ?? airlineName(identity);

const unreadAirlines: Record<AirlinesWhy, string> = {
  noCards: "vAMSYS's airline page shows no airline card.",
  badCard: 'an airline card lacks its name, code or id.',
  noPick: 'an airline card has no button wayPoint knows.',
  notShown: 'vAMSYS did not show its airline page.',
};

/** What is shown of the pilot's airlines: the pick list, the words beside it, and whether "Open the window" goes with them. */
export interface AirlineSays {
  /** Two or more airlines read whole: the pick list. Null: one airline, or none can be told. */
  list: AirlineChoice[] | null;
  words: string | null;
  window: boolean;
  /** A switch runs: nothing else is picked meanwhile. */
  working: boolean;
}

/** The pilot's airlines as the core holds them: never a list in part, never a guess at which is active. */
export function airlineSays(identity: AirlineIdentity | null | undefined): AirlineSays {
  const list = identity?.list && identity.list.length > 1 ? identity.list : null;
  const sw = identity?.switch;
  const name = sw?.name ?? airlineName(identity);
  const says = (words: string | null, window = false) => ({ list, words, window, working: sw?.at === 'working' });
  if (sw) {
    switch (sw.at) {
      case 'working': return says(`Switching to ${name}`);
      case 'done': return says(`vAMSYS now has you at ${name}.` + (sw.bookingNotLooked ? ` wayPoint doesn't know if a booking is open at ${sw.left ?? 'the airline you left'}.` : ''));
      case 'already': return says(`vAMSYS already has you at ${name}. Nothing was pressed.`);
      case 'bookingOpen': return says('You have an open booking in vAMSYS. wayPoint does not switch airlines while one is open.');
      case 'bookingUnknown': return says("wayPoint doesn't know if a booking is open in vAMSYS. It did not switch your airline.", true);
      case 'notConfirmed': return says(`wayPoint pressed ${name}, but vAMSYS did not confirm it. wayPoint doesn't know which airline is active. Check again.`);
      case 'notListed': return says(`vAMSYS no longer lists ${name} as it was shown. Nothing was pressed.`);
      case 'unreadable': return says("Your airlines were not read, so wayPoint pressed nothing.", true);
      case 'signedOut': return says("You're signed out of vAMSYS, so wayPoint pressed nothing. Sign in in the window.", true);
      case 'chooseInWindow': return says('vAMSYS asks which airline. Choose it in the window.', true);
      case 'noAnswer': return says("vAMSYS didn't answer, so wayPoint pressed nothing.");
      case 'notPressed': return says('wayPoint could not make the press in vAMSYS. Nothing was pressed.', true);
    }
  }
  if (identity?.changed) return says(AIRLINE_CHANGED);
  if (!identity?.list && identity?.why) return { list: null, words: `Your airlines were not read: ${unreadAirlines[identity.why]} wayPoint pressed nothing.`, window: true, working: false };
  if (list && !list.some((c) => c.current)) return says("wayPoint doesn't know which of your airlines is active.");
  return says(null);
}

const months = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];
export const dayWords = (date: string) => {
  const [, m, d] = date.split('-').map(Number);
  return `${d} ${months[m - 1] ?? ''}`.trim();
};

/** When the plan was made, with the day unless it is today's (both in UTC), and its aircraft. */
export function planMeta(plan: MadePlan, now: string): string {
  const aircraft = [plan.registration, plan.aircraftIcao].filter(Boolean).join(' ');
  const day = plan.madeAt.slice(0, 10) === now.slice(0, 10) ? '' : `${shortDate(plan.madeAt)}, `;
  return [`Made ${day}${clock(plan.madeAt)}Z`, aircraft || null].filter(Boolean).join(' · ');
}

/**
 * The plan leaves from another airport than the aircraft's, as far as that is known. An airport near the aircraft in the
 * running sim (simNear) is where it may stand: no mismatch.
 */
export function planElsewhere(plan: MadePlan, from: { icao: string; source: 'sim' | 'lastFlight' } | null | undefined, near: string[] = []): string | null {
  if (!from || from.icao === plan.from || near.includes(plan.from)) return null;
  return from.source === 'sim' ? `It departs ${plan.from}. Your aircraft stands at ${from.icao}.` : `It departs ${plan.from}. You landed last at ${from.icao}.`;
}

/** One choice of the aircraft list: registration and type together. */
export interface AircraftChoice {
  registration: string;
  type: string | null;
  /** The words after the type: "flown last". */
  note: string | null;
  held: boolean;
  /** A SimBrief airframe's id, when the choice is one. */
  airframe?: string;
}
export interface AircraftGroup { title: string; note: string | null; choices: AircraftChoice[] }

const byType = (choices: AircraftChoice[], note: (type: string | null) => string | null): AircraftGroup[] => {
  const groups = new Map<string, AircraftGroup>();
  for (const c of choices) {
    const key = c.type ?? 'Type not known';
    if (!groups.has(key)) groups.set(key, { title: key, note: note(c.type), choices: [] });
    groups.get(key)!.choices.push(c);
  }
  return [...groups.values()];
};

/** The groups of the airline's aircraft, in their order. */
export const FLEET = { here: 'In your sim', not: 'Not in your sim', unknown: 'Not known', booked: 'Booked by another pilot' } as const;
const bare = (registration: string) => registration.toUpperCase().replaceAll('-', '');

/**
 * The airline's allowed fleet for the flight: what is free and in the sim, what is not in it, and what another pilot has booked.
 * The airline writes a type as "Example Twinjet XTWN-200", the sim as a code: where no word of the name is a code of the sim, it is not known.
 */
export function fleetGroups(fleet: FleetRow[], sim: OfferedAircraft[], lastFlown: string | null): { title: string; choices: AircraftChoice[] }[] {
  // The aircraft flown last is offered without being in the sim: only what a livery tells of it shows that it is.
  const there = sim.filter((a) => a.source !== 'last' || a.livery || a.typeFrom === 'found');
  const registrations = new Set(there.map((a) => bare(a.registration))), codes = new Set(there.map((a) => a.aircraftType)), last = lastFlown && bare(lastFlown);
  const titleOf = (f: FleetRow) => (f.bookedByAnother ? FLEET.booked : registrations.has(bare(f.registration)) ? FLEET.here : f.typeName?.toUpperCase().split(/[^A-Z0-9]+/).some((word) => codes.has(word)) ? FLEET.not : FLEET.unknown);
  const isLast = (f: FleetRow) => bare(f.registration) === last, all = [...fleet].sort((a, b) => Number(isLast(b)) - Number(isLast(a)) || a.registration.localeCompare(b.registration));
  return Object.values(FLEET).map((title) => ({ title, choices: all.filter((f) => titleOf(f) === title).map((f) => ({ registration: f.registration, type: f.typeName, held: f.bookedByAnother, note: isLast(f) ? 'flown last' : null })) })).filter((g) => g.choices.length);
}

/** The airline a callsign names: its three letters before a number. Null where it names none. */
export const callsignAirline = (callsign: string): string | null => /^([A-Z]{3})\d/.exec(callsign)?.[1] ?? null;

/** The national part of a registration: what is before its hyphen, else the letters before its first digit. */
export const nationalPrefix = (registration: string): string | null =>
  (/^([A-Z0-9]+)-/.exec(registration) ?? /^([A-Z]+)\d/.exec(registration))?.[1] ?? null;

/**
 * Whether an aircraft is known to be the airline's: by its livery's own code first, else by the flights before.
 * Null is "can't tell", and nothing is said of it.
 */
export function isOf(aircraft: OfferedAircraft, airline: string | null): boolean | null {
  if (!airline) return null;
  if (aircraft.airlineCode) return aircraft.airlineCode === airline;
  return aircraft.flownFor?.includes(airline) ? true : null;
}

/** The aircraft that fit the airline: its own, then those registered where most of its own are. Empty when nothing tells. */
export function fitting(aircraft: OfferedAircraft[], airline: string | null): { own: OfferedAircraft[]; near: OfferedAircraft[] } {
  const own = aircraft.filter((a) => isOf(a, airline));
  const counts = new Map<string, number>();
  for (const a of own) {
    const prefix = nationalPrefix(a.registration);
    if (prefix) counts.set(prefix, (counts.get(prefix) ?? 0) + 1);
  }
  const most = Math.max(0, ...counts.values());
  const home = new Set([...counts].filter(([, n]) => n === most).map(([prefix]) => prefix));
  return { own, near: aircraft.filter((a) => !own.includes(a) && home.has(nationalPrefix(a.registration) ?? '')) };
}

/** The sim's liveries joined with the pilot's SimBrief airframes. Those that fit the callsign's airline come first. */
export function ownGroups(offer: Snapshot['offer'], airline: string | null = null): AircraftGroup[] {
  const last = offer?.lastFlown ?? null;
  const sim = (offer?.aircraft ?? []).map((a) => ({
    registration: a.registration, type: a.aircraftType, held: false,
    note: a.registration === last ? 'flown last' : a.source === 'sim' ? 'in the sim now' : a.livery ?? null,
  }));
  const { own, near } = fitting(offer?.aircraft ?? [], airline);
  const choicesOf = (list: OfferedAircraft[]) => list.map((a) => sim.find((c) => c.registration === a.registration)!);
  const rest = sim.filter((c) => ![...own, ...near].some((a) => a.registration === c.registration));
  const groups = own.length === 0 ? byType(sim, () => 'in your sim') : [
    { title: `Fits ${airline}`, note: 'in your sim', choices: choicesOf([...own, ...near]) },
    ...(rest.length ? [{ title: 'Other aircraft', note: 'in your sim', choices: rest }] : []),
  ];
  const frames = (offer?.airframes ?? []).map((f) => ({
    registration: f.registration ?? f.name, type: f.aircraftType, held: false, note: f.name, airframe: f.id,
  }));
  if (frames.length) groups.push({ title: 'SimBrief airframes', note: 'saved in SimBrief', choices: frames });
  return groups;
}

// The chain.
export type ChainId = 'book' | 'plan' | 'file' | 'start' | 'connect' | 'record';
export type ChainState = 'waiting' | 'working' | 'done' | 'needs' | 'off';
export interface ChainStep { id: ChainId; name: string; tool: string; state: ChainState }

const names: Record<ChainId, string> = { book: 'Book', plan: 'Plan', file: 'File', start: 'Launch', connect: 'Connect', record: 'Track' };

/** What Dispatch will do for the scenario. Offline drops File and Connect; a free flight only starts and records. */
export function chainFor(scenario: ScenarioId, startTools: string, planMade = false, inBrowser = false): ChainStep[] {
  const airline = isAirline(scenario);
  const steps: [ChainId, string][] = [
    ...(airline ? [['book', nameOf('airline')] as [ChainId, string]] : []),
    ...(hasPlan(scenario) ? [['plan', airline ? 'with the booking' : planMade ? 'The plan already made' : inBrowser ? `${nameOf('planner')}, in your browser` : nameOf('planner')] as [ChainId, string]] : []),
    ...(isOnline(scenario) ? [['file', networkOf(scenario)] as [ChainId, string]] : []),
    ['start', startTools],
    ...(isOnline(scenario) ? [['connect', nameOf('client')] as [ChainId, string]] : []),
    ...(hasPlan(scenario) ? [] : [['record', 'wayPoint'] as [ChainId, string]]),
  ];
  return steps.map(([id, tool]) => ({ id, name: names[id], tool, state: 'waiting' }));
}

const open = (a: PlanAsk | undefined) => !!a && (a.state === 'current' || a.state === 'waiting');
const closed = (a: PlanAsk | undefined) => !!a && (a.state === 'seen' || a.state === 'done');

/**
 * How far Dispatch has got on the open flight, step by step, from what the flight says: the booking and plan ask, the
 * filing ask, the run of starting and the connect ask. Nothing is guessed: a step the flight says nothing of waits.
 */
export function chainProgress(snapshot: Snapshot, startTools: string): ChainStep[] {
  const flight = snapshot.flight;
  const scenario = (flight?.start?.scenario ?? 'justFly') as ScenarioId;
  const inBrowser = !!snapshot.setup.simBriefInBrowser;
  const steps = chainFor(scenario, startTools, false, inBrowser);
  if (!flight) return steps;
  const asks = flight.asks ?? [];
  const ask = (id: string) => asks.find((a) => a.id === id);
  const making = ask('makePlan');
  const planned = !!flight.plan || closed(making);
  const filing = ask('submitFiling');
  const connect = ask('connect');
  const run = flight.starting;
  return steps.map((s) => {
    switch (s.id) {
      case 'book': {
        const w = making?.window;
        if (planned) return { ...s, state: 'done', tool: w === 'booked' || !flight.plan ? 'Booked' : 'From your plan' };
        if (w === 'booked') return { ...s, state: 'done', tool: 'Booked' };
        if (w === 'working') return { ...s, state: 'working', tool: 'Booking' };
        if (w === 'waiting') return { ...s, state: 'needs', tool: 'Your turn' };
        if (w === 'stopped') return { ...s, state: 'needs', tool: snapshot.setup.bookForMe ? 'Stopped' : 'Your turn' };
        if (!open(making)) return s;
        return flight.planRead?.state === 'checking' ? { ...s, state: 'working', tool: readingWords('plan') } : { ...s, state: 'needs', tool: 'Yours to make' };
      }
      case 'plan':
        if (planned) return { ...s, state: 'done', tool: flight.plan ? 'Plan read' : '' };
        if (making?.state === 'skipped') return { ...s, state: 'off', tool: 'Skipped' };
        if (isAirline(scenario) && making?.window !== 'booked') return s;
        if (!open(making)) return s;
        if (flight.planRead?.state === 'checking') return { ...s, state: 'working', tool: readingWords('plan') };
        if (isAirline(scenario) || making?.window === 'working') return { ...s, state: 'working', tool: 'Generating the plan' };
        // Generate is the pilot's to press, or the window waits for them.
        return { ...s, state: 'needs', tool: inBrowser ? 'Generate in your browser' : 'Your turn' };
      case 'file':
        if (closed(filing)) return { ...s, state: 'done', tool: 'Filed' };
        if (filing?.state === 'skipped') return { ...s, state: 'off', tool: 'Skipped' };
        if (filing?.window === 'limited') return { ...s, state: 'working', tool: filing.until ? `Until ${shortTime(filing.until)}Z` : 'Waiting' };
        if (filing?.window === 'waiting' || filing?.window === 'stopped') return { ...s, state: 'needs', tool: filing.window === 'waiting' ? 'Your turn' : 'Stopped' };
        return open(filing) ? { ...s, state: 'working', tool: 'Filing' } : s;
      case 'start': {
        if (!run) return snapshot.sim.state === 'running' || snapshot.sim.state === 'paused' ? { ...s, state: 'done', tool: 'Sim running' } : s;
        if (runHalted(run)) return { ...s, state: 'needs', tool: run.held ? 'Waits for your word' : run.sim === 'closed' ? 'MSFS closed' : 'MSFS not ready' };
        if (run.held) return { ...s, tool: run.heldFor ? `Waiting for ${heldWords[run.heldFor]}` : 'Waiting' };
        // Done only when every program that should run was seen running, or the pilot closed its ask.
        const missing = missingWords(run);
        if (run.missing.length && !run.live) return { ...s, state: 'needs', tool: missing! };
        if (run.sim === 'waiting') return { ...s, state: 'working', tool: `Waiting for MSFS, then ${run.next ?? 'the next app'}` };
        if (run.live) return { ...s, state: 'working', tool: 'Starting' };
        if (simComing(snapshot) === 'loading') return { ...s, state: 'working', tool: 'MSFS is loading' };
        if (missing) return { ...s, tool: missing };
        return { ...s, state: 'done', tool: doneWords(run) };
      }
      case 'connect':
        if (closed(connect)) return { ...s, state: 'done', tool: 'Connected' };
        return open(connect) ? { ...s, state: 'working', tool: 'Connecting' } : s;
      case 'record':
        return snapshot.recorder.state === 'recording' ? { ...s, state: 'done', tool: 'Tracking' } : s;
      default:
        return s;
    }
  });
}

/** Dispatch is at work, stands still, or has a program missing: Fly's own page goes on, with the start order where the flight was picked. */
export const dispatching = (snapshot: Snapshot | null): boolean => passShown(snapshot) && (runShown(snapshot!.flight!.starting) || runShort(snapshot!.flight!.starting));

/** The pass stays on the flight page until Dispatch's chain is through or the aircraft leaves the stand. */
export function passShown(snapshot: Snapshot | null): boolean {
  const flight = snapshot?.flight;
  if (!flight?.start || flight.status !== 'open' || flight.interruption) return false;
  if (snapshot!.stage.id && snapshot!.stage.id !== 'prepare') return false;
  return true;
}


export const shortTime = (iso: string | null) => (iso ? clock(iso) : null);
