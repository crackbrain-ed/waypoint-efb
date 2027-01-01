// All formatting and wording, as pure functions.
import { TRY_AGAIN } from './phrases.ts';
import type { ClosingView, LeftOpen, Snapshot, StageId } from './state.ts';
import { SCENARIO, TRACKER_CANT_TELL, UNTIL_TOLD } from './oldNames.ts';
import { flownWith, knownTool, toolOf, withRole } from './tools.ts';
import { formatTime } from './wire/format.ts';
import { say } from './wire/names.ts';

export const stages: { id: StageId; name: string; icon: string; done: string }[] = [
  { id: 'prepare', name: 'Prepare', icon: 'stage-prepare', done: 'Started' },
  { id: 'taxiOut', name: 'Taxi out', icon: 'stage-taxi-out', done: 'Off blocks' },
  { id: 'climb', name: 'Climb', icon: 'stage-climb', done: 'Take-off' },
  { id: 'cruise', name: 'Cruise', icon: 'stage-cruise', done: 'Top of climb' },
  { id: 'descent', name: 'Descent', icon: 'stage-descent', done: 'Top of descent' },
  { id: 'approach', name: 'Approach', icon: 'stage-approach', done: 'Below 3,000 ft' },
  { id: 'taxiIn', name: 'Taxi in', icon: 'stage-taxi-in', done: 'Landing' },
  { id: 'onStand', name: 'On stand', icon: 'stage-on-stand', done: 'Started' },
];

/** Null for a stage this page doesn't know, so a newer file never takes the page down. */
export const stageName = (id: StageId): string | null => stages.find((s) => s.id === id)?.name ?? null;

export interface RailEntry {
  id: StageId;
  name: string;
  icon: string;
  state: 'done' | 'current' | 'upcoming' | 'gap';
  fact: string | null;
}

/** `current` is the stage the screen draws: On stand stays after the sim has closed. */
export function stageRail(s: Snapshot, current: StageId | null = s.stage.id): RailEntry[] {
  const seen = new Map((s.flight?.stages ?? []).map((e) => [e.id, e]));
  const currentIndex = stages.findIndex((x) => x.id === current);
  const lastSeen = Math.max(-1, ...stages.map((x, i) => (seen.has(x.id) ? i : -1)));
  const limit = currentIndex >= 0 ? currentIndex : lastSeen;
  const fact = (verb: string, at: string | null) => (at ? `${verb} ${formatTime(at)}` : 'Time not recorded');

  return stages.map(({ id, name, icon, done }, i): RailEntry => {
    const entry = seen.get(id);
    if (id === current) {
      const started = id === 'prepare' ? s.flight?.start : null;
      const since = started ? fact('Since Start,', started.at) : fact('Since', s.stage.since ?? entry?.at ?? null);
      return { id, name, icon, state: 'current', fact: since };
    }
    // What was flown stays done, also after the stage has moved back (a go-around, a return to stand).
    if (entry) return { id, name, icon, state: 'done', fact: fact(entry.repeat ? 'Started' : done, entry.at) };
    if (i > limit) return { id, name, icon, state: 'upcoming', fact: null };
    return { id, name, icon: 'gap', state: 'gap', fact: 'Not recorded' };
  });
}

/** Why the stage is not known. Those of a value have words of their own, with the value. */
type StageReason = NonNullable<Snapshot['stage']['reason']>;
const reasons: Record<StageReason, string> = {
  simOff: "MSFS isn't running",
  noFlight: 'no flight is loaded',
  notRecording: 'nothing is being tracked',
  ambiguous: "the aircraft doesn't say",
};

/** MSFS's program is up and the link to it is not yet: it is not said to be off. */
export const simNotLinkedYet = (s: Snapshot) => s.sim.state === 'off'
  && !!s.tools?.some((t) => t.id === 'msfs2024' && (t.state === 'running' || t.state === 'wasRunning'));

/** A reason in words, as the program stands now. */
export const reasonText = (s: Snapshot, reason: StageReason): string =>
  reason === 'simOff' && simNotLinkedYet(s) ? "MSFS isn't connected yet" : reasons[reason];

export function cantTell(s: Snapshot): string | null {
  return s.stage.id ? null : `Phase not known · ${reasonText(s, s.stage.reason ?? 'ambiguous')}`;
}

/** The same reason as a sentence, for the line under the Stage vital. */
export function cantTellReason(s: Snapshot): string {
  const reason = reasonText(s, s.stage.reason ?? 'ambiguous');
  return `${reason[0].toUpperCase()}${reason.slice(1)}.`;
}

/** Connected and no sample yet: that is not silence. */
export const waitingForFlight = (s: Snapshot) => s.sim.state === 'noData' && s.sim.lastSampleAt === null;

/** MSFS's program runs and does not answer yet: still loading, given up on after its 15 minutes, or gone quiet after it did answer. */
export function simComing(s: Snapshot): 'loading' | 'notReady' | 'notConnected' | null {
  if (s.sim.state !== 'off') return null;
  if (s.sim.loading) return s.flight?.starting?.sim === 'notReady' ? 'notReady' : 'loading';
  return simNotLinkedYet(s) ? 'notConnected' : null;
}

export function navFoot(s: Snapshot): { name: string; state: string; icon: string | null; status: string } {
  const name = s.sim.name ?? 'MSFS';
  const coming = simComing(s);
  if (coming === 'loading') return { name, state: 'Loading', icon: 'loader', status: 'idle' };
  if (coming) return { name, state: coming === 'notReady' ? 'Not ready' : 'Not connected', icon: 'hourglass', status: 'idle' };
  if (s.sim.state === 'off') return { name, state: 'Off', icon: 'idle', status: 'not-connected' };
  if (s.sim.mainMenu && s.sim.state === 'running') return { name, state: 'Main menu', icon: 'idle', status: 'idle' };
  if (s.sim.state === 'paused') return { name, state: 'Paused', icon: 'paused', status: 'running' };
  if (waitingForFlight(s)) return { name, state: 'Waiting for a flight', icon: 'idle', status: 'idle' };
  if (s.sim.state === 'noData') return { name, state: 'No reading', icon: 'stale', status: 'stale' };
  return { name, state: 'Running', icon: null, status: 'ok' };
}

export interface BannerText {
  tone: 'neutral' | 'needs-you' | 'info';
  icon: string;
  title: string;
  body: string;
  /** Set on the line about closing the tools, on the countdown to a press in Pegasus and on an app's notice. */
  id?: 'closing' | 'pegasus' | 'vpilot' | 'app' | 'backup';
  /** Words that tick: shown after the title and not read out. */
  count?: string;
  action?: { label: string; run: () => void; primary?: true };
  second?: { label: string; run: () => void };
  /** What its presses answer, after the body: where they are not there, neither is this. */
  offer?: string;
}

const needsYou = (title: string, body: string): BannerText => ({ tone: 'needs-you', icon: 'needs-you', title, body });
const afterClimb: StageId[] = ['cruise', 'descent', 'approach', 'taxiIn', 'onStand'];

/** At most two. Away from the flight page only the connection and the store have something to say. */
export function banners(s: Snapshot | null, socketLost: boolean, onFlight = true): BannerText[] {
  const out: BannerText[] = [];
  if (socketLost) out.push(needsYou("wayPoint isn't answering", onFlight ? 'The values below may be old.' : 'What you see may be old.'));
  // The line that offers a backup says it already.
  if (s?.recorder.state === 'failed' && !(s.backup && s.backup.state !== 'failed' && s.backup.state !== 'beside' && !socketLost && !onFlight)) {
    const unusable = s.recorder.problem === 'store-newer' || s.recorder.problem === 'store-unreadable';
    out.push(s.recorder.problem === 'backups-unavailable'
      ? needsYou("wayPoint can't read your backups", 'Your flights file is missing, and nothing is being saved. Another program may be holding the backups. Close it, or restart wayPoint.')
      : unusable
      ? needsYou("wayPoint can't use your flights file", 'Nothing is being saved.')
      : needsYou("wayPoint can't save the flight", 'It keeps trying.'));
  }
  if (!onFlight || !s) return out.slice(0, 2);
  if (!socketLost && s.sim.state === 'noData' && !waitingForFlight(s)) {
    out.push({
      tone: 'neutral', icon: 'stale',
      title: "MSFS isn't sending data",
      body: `since ${formatTime(s.sim.since)}. Values read from the sim stopped at that moment.`,
    });
  }
  const f = s.flight;
  if (f && f.status === 'open' && f.active && !f.start && !f.stages.some((e) => afterClimb.includes(e.id))) {
    out.push({
      tone: 'info', icon: 'record',
      title: 'wayPoint started tracking by itself',
      body: `at ${formatTime(f.startedAt)}, with no flight open. Nothing else was started.`,
    });
  }
  return out.slice(0, 2);
}

export const leftOpenReasons: Record<LeftOpen, string> = {
  notReported: "its flight isn't reported yet",
  reportUnproven: "its log doesn't show that the report went through",
  [TRACKER_CANT_TELL]: "its log doesn't show whether the flight was reported",
  stillOpen: "didn't close",
  noWindow: 'has no window to close, only its tray icon',
  asking: 'is asking you something',
  otherPlace: 'runs from another folder',
  noPath: "wayPoint doesn't know where it is installed",
  cantRead: "wayPoint can't read it",
  refused: "Windows didn't let wayPoint ask it",
  noHelper: "wayPoint's helper didn't start",
  cantTell: 'not known if it is running',
  declined: "you didn't say Yes to Windows; close it yourself",
};
export const AS_ADMINISTRATOR = 'runs as administrator';
/** Why an app stays open. `asks`: with the setting on, Windows may be asked about one that runs as administrator. */
export function leftOpenReason({ why, administrator }: Pick<ClosingView['tools'][number], 'why' | 'administrator'>, asks: boolean): string {
  if (administrator && why === 'refused') return asks ? "Windows wasn't asked about it this time; close it yourself" : AS_ADMINISTRATOR;
  const reason = leftOpenReasons[why ?? 'cantTell'] ?? leftOpenReasons.cantTell;
  return administrator && why === 'stillOpen' ? `${reason}; close it yourself` : reason;
}

const info = (title: string, body = ''): BannerText => ({ tone: 'info', icon: 'info', title, body, id: 'closing' });

/** An app of the pilot's brings its own name. */
const name = (t: { id: string; name?: string }) => t.name ?? toolOf(t.id).name;

/** So many of them are named, and the others are a figure. */
const NAMED = 3;
export function listed(names: readonly string[]): string {
  const first = names.slice(0, names.length > NAMED ? NAMED : -1).join(', '), rest = names.length - NAMED, last = names.at(-1) ?? '';
  return rest > 0 ? `${first} and ${rest} more` : first ? `${first} and ${last}` : last;
}

/** What Windows will ask about before the apps close. With the setting off it asks nothing. */
export function windowsAsks({ setup, closing }: Snapshot): string {
  const asked = setup.closeAdministrators ? closing?.administrator ?? [] : [];
  return asked.length ? `Windows will ask once for administrator rights, to close ${listed(asked.map(name))}.` : '';
}

/** The line about closing the tools. None with the socket lost: the number would be old and the button could not reach wayPoint. */
export function closingBanner(s: Snapshot | null, socketLost: boolean, keep: (round: number) => void): BannerText | null {
  const c = s?.closing;
  if (!c || socketLost) return null;
  const action = { label: 'Keep them open', run: () => keep(c.round) };
  switch (c.state) {
    case 'countdown':
      return { ...needsYou('MSFS closed. Closing your apps', windowsAsks(s)), id: 'closing', count: ` in ${c.secondsLeft} s`, action };
    case 'held':
      return { ...needsYou("MSFS closed. wayPoint doesn't know if it is back, so it waits before closing your apps.", ''), id: 'closing', action };
    case 'closing':
      return info(s.sim.state === 'off' ? 'MSFS closed. Closing your apps.' : 'Closing your apps.');
    case 'left':
      return info(`Still open: ${c.tools.map(name).join(', ')}`,
        c.tools.map((t) => `${name(t)}: ${leftOpenReason(t, s.setup.closeAdministrators === true)}.`).join(' '));
    case 'flightCantTell':
      return info("MSFS closed. Your apps stay open: wayPoint doesn't know if a flight is under way.");
    default:
      return null;
  }
}

type Leave = (flightId: string, round: number) => void;

const TRACKER_TITLES: Record<string, string> = {
  continue: "Passing Pegasus's notice",
  refresh: 'Refreshing your bookings in Pegasus',
  next: 'Opening your booking in Pegasus',
  start: 'Starting your flight in Pegasus',
  forward: 'Passing an extra page in Pegasus',
  complete: 'Completing your flight in Pegasus',
  submit: 'Sending your report in Pegasus',
};

/** The countdown to a press in Pegasus. None with the socket lost, as with closing. */
function pegasusBanner(s: Snapshot | null, socketLost: boolean, leave: Leave): BannerText | null {
  const p = s?.pegasus;
  if (!p || socketLost) return null;
  return {
    ...needsYou(TRACKER_TITLES[p.step] ?? 'Pressing a button in Pegasus', ''),
    id: 'pegasus', count: ` in ${p.secondsLeft} s`, action: { label: 'Leave it to me', run: () => leave(p.flightId, p.round) },
  };
}

const disconnects = () => ({ title: say('wayPoint disconnects you from {network}'), body: 'Press Stop to stay online.' });
/** The countdown before wayPoint disconnects, in the words of the notification. */
export const disconnectsIn = (seconds: number) => ({ text: `${disconnects().title} in ${seconds} s.`, second: disconnects().body });

/** The countdown to connecting or disconnecting vPilot, which the flight page shows in its action bar. */
function vpilotBanner(s: Snapshot | null, socketLost: boolean, stop: Leave): BannerText | null {
  const ask = s?.flight?.asks?.find((a) => a.countdown);
  if (!ask?.countdown || socketLost) return null;
  const { round, secondsLeft } = ask.countdown;
  const flightId = s!.flight!.id;
  const { title, body } = ask.id === 'disconnect' ? disconnects() : { title: ask.title, body: '' };
  return { ...needsYou(title, body), id: 'vpilot', count: ` in ${secondsLeft} s`, action: { label: 'Stop', run: () => stop(flightId, round) } };
}

/** The countdown alone, which a question's dialog draws too. */
export function countdownBanner(
  s: Snapshot | null, socketLost: boolean, keep: (round: number) => void, leave: Leave, stop: Leave | null = null,
): BannerText | null {
  return pegasusBanner(s, socketLost, leave)
    ?? (s?.closing?.state === 'countdown' || s?.closing?.state === 'held' ? closingBanner(s, socketLost, keep) : null)
    ?? (stop ? vpilotBanner(s, socketLost, stop) : null);
}

const appWhy = {
  needsAdmin: "It asks for administrator rights and Windows' prompt was not accepted.",
  missing: "wayPoint can't find its file.",
  refused: "Windows didn't start it.",
  cantTell: "wayPoint couldn't check it safely, so it didn't start it.",
  badOptions: 'Start options can have up to 200 characters, on one line.',
};

/** The oldest notice about the pilot's apps. None with the socket lost: its buttons could not reach wayPoint. */
export function appBanner(
  s: Snapshot | null, socketLost: boolean, answer: (key: string, start: boolean) => void, refused: { key: string; words: string } | null = null,
): BannerText | null {
  const n = s?.appNotices?.[0];
  if (!n || socketLost) return null;
  const said = refused?.key === n.key ? refused.words : null;
  const base: BannerText = { ...needsYou(`${n.name} didn't start`, said ?? appWhy[n.why ?? 'cantTell']), id: 'app' };
  // The core takes a second try of this one alone.
  if (n.kind === 'failed' && n.why === 'needsAdmin') return {
    ...base, ...(!said && { offer: 'Start it yourself, or let wayPoint try again.' }),
    action: { label: TRY_AGAIN, run: () => answer(n.key, true) }, second: { label: 'Not now', run: () => answer(n.key, false) },
  };
  if (n.kind === 'failed') return { ...base, action: { label: 'Close', run: () => answer(n.key, false) } };
  return {
    ...base,
    title: `${n.name} has changed since you added it`, body: said ?? 'An update does that too.', ...(!said && { offer: 'Start it?' }),
    action: { label: 'Start', run: () => answer(n.key, true) }, second: { label: "Don't start", run: () => answer(n.key, false) },
  };
}

export interface Ask {
  title: string;
  /** Everything End as incomplete drops or keeps, one sentence each. */
  consequences: string[];
  waiting: boolean;
}

const causes = {
  simClosed: 'MSFS stopped at',
  coreRestart: 'wayPoint was closed at',
  flightReplaced: 'The flight in MSFS changed at',
};

export function ask(s: Snapshot): Ask | null {
  const i = s.flight?.interruption;
  if (!i) return null;
  const since = i.recordingSince ? formatTime(i.recordingSince) : null;
  const consequences: string[] = [];
  if (since && i.onEnd === 'dropped') consequences.push(`What was recorded since ${since} is dropped.`);
  if (i.keptSince && i.onEnd === 'newFlight') {
    const flights = i.keptFlights > 1 ? `${i.keptFlights} new flights` : 'a new flight';
    consequences.push(`What was recorded since ${formatTime(i.keptSince)} stays as ${flights}.`);
    if (i.droppedSince) consequences.push(`The rest recorded since ${formatTime(i.droppedSince)} is dropped.`);
  }
  return {
    title: `${causes[i.cause]} ${formatTime(i.at)}`,
    consequences,
    waiting: i.resumeWaiting,
  };
}

/** The scenarios wayPoint brings: what a scenario has is asked here, never by its id. Any other is what the core's catalogue says of it. */
export const scenarioTable = [
  { id: SCENARIO.airlineOnline, hasPlan: true, online: true, airline: true },
  { id: SCENARIO.airlineOffline, hasPlan: true, online: false, airline: true },
  { id: SCENARIO.plannedOnline, hasPlan: true, online: true, airline: false },
  { id: SCENARIO.plannedOffline, hasPlan: true, online: false, airline: false },
  { id: 'justFly', hasPlan: false, online: false, airline: false },
] as const;
export type ScenarioId = (typeof scenarioTable)[number]['id'];
/** What the plugin with this role is called; the name it had before there were plugins, until the catalogue is there. */
export const nameOf = (role: keyof typeof UNTIL_TOLD): string => knownTool(withRole(role))?.name ?? UNTIL_TOLD[role];
const named = (who: string | null, network: string | null, airline: boolean) =>
  !who ? 'Free flight' : !network ? `${who} offline` : `${who} ${airline ? 'online on' : 'and'} ${network}`;
interface Scenario { name: string; hasPlan: boolean; online: boolean; airline: boolean }
function scenarioOf(id: string | null | undefined): Scenario | undefined {
  const own = scenarioTable.find((s) => s.id === id);
  if (own) {
    const who = own.airline ? nameOf('airline') : own.hasPlan ? nameOf('planner') : null;
    return { ...own, name: named(who, own.online ? nameOf('network') : null, own.airline) };
  }
  const way = flownWith(id);
  if (!way) return undefined;
  const { airline, planner, network } = way;
  const who = airline ?? planner;
  return { name: named(who ? toolOf(who).name : null, network ? toolOf(network).name : null, !!airline), hasPlan: !!planner, online: !!network, airline: !!airline };
}
export const scenarioName = (id: string) => scenarioOf(id)?.name ?? 'A scenario this page does not know';
/** The network of a scenario's flights, by name. One of wayPoint's own, or none, has the name before the catalogue is there too. */
export function networkOf(id: string | null | undefined): string {
  const network = flownWith(id)?.network;
  if (network) return toolOf(network).name;
  return !id || scenarioTable.some((s) => s.id === id) ? nameOf('network') : 'the network';
}
export const hasPlan = (id: string | null | undefined) => scenarioOf(id)?.hasPlan ?? false;
/** Whether this page knows how a way is flown. One of its own it does; one of a plugin only where a plan is made for it. Another one would look like a free flight. */
export const knowsWay = (id: string | null | undefined) => scenarioTable.some((s) => s.id === id) || hasPlan(id);
export const isAirline = (id: string | null | undefined) => scenarioOf(id)?.airline ?? false;
export const isOnline = (id: string | null | undefined) => scenarioOf(id)?.online ?? false;

/** What the first switch says; the second says the network or offline, which a free flight has not. */
export type FlightKind = 'airline' | 'planned' | 'free';

/** The first choice's words. The pass says the same ones, before and after Dispatch. */
export const kindName = (kind: FlightKind): string => (kind === 'free' ? 'Free flight' : nameOf(kind === 'airline' ? 'airline' : 'planner'));
export function kindNameOf(id: string): string {
  const way = scenarioTable.some((s) => s.id === id) ? undefined : flownWith(id);
  const who = way?.airline ?? way?.planner;
  return who ? toolOf(who).name : kindName(switchesOf(id).kind);
}

export function scenarioFor(kind: FlightKind, online: boolean): ScenarioId {
  return kind === 'free' ? 'justFly' : scenarioTable.find((s) => s.airline === (kind === 'airline') && s.hasPlan && s.online === online)!.id;
}

export function switchesOf(id: string | null | undefined): { kind: FlightKind; online: boolean } {
  const s = scenarioOf(id);
  return { kind: s?.airline ? 'airline' : s?.hasPlan ? 'planned' : 'free', online: s?.online ?? false };
}

