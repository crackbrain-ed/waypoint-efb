// Flows as data: the steps of a flight, who does each of them, and the rows that open under one. The words of the core's own lines go in as
// they come; every switch shows what the setup said last. A step whose plugin is off is the pilot's, and what is saved for it stays.
import { askQueue } from '../asks.ts';
import { findHelp, findLink } from '../findHelp.ts';
import { flightOpen } from '../flightEnd.ts';
import { OPTIONS_EXAMPLE, SAME_HARDWARE } from '../oldNames.ts';
import type { AppMoment, AppRow, FlowLine, PluginCatalogue, SessionState, SetupView, Snapshot } from '../state.ts';
import { roleOf, SIM, type Role } from '../tools.ts';
import { AS_ADMINISTRATOR, leftOpenReason, scenarioFor, switchesOf, type FlightKind, type ScenarioId } from '../viewModel.ts';
import { shortDate } from '../wire/format.ts';
import { nameOf, plain, say } from '../wire/names.ts';
import { live, plugins as read, setup } from '../wire/select.ts';
import { DISCONNECT_AFTER, PC_ONLY, type RowPress, type SettingRow } from './settings.ts';

/** What the page knows as it draws. */
export interface FlowTold {
  s: Snapshot;
  view: SetupView;
  catalogue: PluginCatalogue;
  lost: boolean;
  place: 'pc' | 'device';
  /** The sim's tablet: what starts and closes apps is set on the PC. */
  tablet: boolean;
  scenario: ScenarioId;
  /** The rows whose steps of "Where do I find it?" are open. */
  open: ReadonlySet<string>;
  /** The first start: it says nothing of versions. */
  noVersions?: boolean;
}
export type StepId = 'book' | 'plan' | 'file' | 'start' | 'connect' | 'report';
interface Mark { text: string; tone?: 'caution'; wire?: 'plg.off' }

export interface FlowApp {
  id: string;
  name: string;
  on: boolean;
  /** Where a part of the list begins. */
  part?: string;
  state?: Mark;
  notes: string[];
  /** The press behind its switch. Without one a word or a link stands there. */
  press?: 'flows.app.on' | 'flows.startTool.start' | 'first.save.tools' | 'plg.use.app';
  /** What its switch is called, where it does not start the app. */
  switchName?: string;
  word?: string;
  link?: RowPress;
  way: { earlier: string | null; later: string | null } | null;
  says: string[];
  rows: SettingRow[];
}
export interface FlowStep {
  id: StepId;
  icon: string;
  name: string;
  by: string;
  wire?: 'plg.off';
  /** What is saved for it. */
  on: boolean;
  /** Whether wayPoint does it now: not while its app is not found, nor without the planner. Left out where that is what is saved. */
  does?: boolean;
  state?: Mark;
  notes: string[];
  still?: boolean;
  word?: string;
  link?: RowPress;
  /** What puts it right, beside its switch: under its line while it is shut. Open, its rows have it. */
  fix?: RowPress;
  says: string[];
  apps?: FlowApp[];
  rows: SettingRow[];
}
export interface Flow {
  does: string;
  of: string;
  yours: string;
  flown?: string;
  steps: FlowStep[];
  /** What wayPoint does after the flight without a step of its own. */
  after: SettingRow[];
}

/** The row that "Show the setting" leads to. */
export const ADMINISTRATORS = 'flow-closing-administrator';
export const accountOf = (step: StepId) => `flow-${step}-account`;
const words: Record<StepId, [icon: string, name: string]> = {
  book: ['ticket', 'Book the flight'], plan: ['route-plane', 'Generate the plan'], file: ['globe', 'File the plan'], start: ['power', 'Start your apps'],
  connect: ['headset', 'Connect to the network'], report: ['file', 'Send the report'],
};
const jobs = { book: 'airline', plan: 'planner', file: 'network', connect: 'client', report: 'tracker' } as const satisfies Partial<Record<StepId, Role>>;
const signed: Record<SessionState, string> = { checking: 'Checking the sign-in', signedIn: 'Signed in', signedOut: 'Not signed in', cantTell: 'Sign-in not checked' };
/** That an app is not running is the usual state, and not said. */
const running: Record<Exclude<AppRow['state'], 'notRunning'>, string> = {
  running: 'It is running.', cantTell: 'Not known if it is running.', startedBySim: 'The sim starts it.', missing: "wayPoint can't find its file.",
};
const RUNS_AS_ADMINISTRATOR = 'It runs as administrator.';
const runs = ({ state, administrator }: Pick<AppRow, 'state' | 'administrator'>) => [...(state === 'notRunning' || (administrator && state === 'running') ? [] : [running[state]]), ...(administrator ? [RUNS_AS_ADMINISTRATOR] : [])];
const moments: { id: AppMoment; text: string }[] = [
  { id: 'withWayPoint', text: 'With wayPoint' }, { id: 'beforeSim', text: 'Before MSFS' }, { id: 'simRuns', text: 'After MSFS is ready' },
];
const partOf = { with: 'With wayPoint', before: 'Before MSFS', sim: 'The sim', after: 'After MSFS is ready', off: 'Not started by wayPoint' } as const;
const NOT_FOUND: Mark = { text: 'Not found', tone: 'caution' }, ON_THE_PC = 'Change this on the PC.';
/** The core's lines are no sentences yet. */
const ended = (text: string) => (/[.?!]$/.test(text) ? text : `${text}.`);
/** Two names side by side have room for so many letters. */
const LONGEST_CHOICE = 12;

/** The two choices of the head: who the flight is flown with, and the network. A free flight has no second one. */
export function flowHead(scenario: ScenarioId) {
  const { kind, online } = switchesOf(scenario), network = say('{network}');
  const ways: { id: FlightKind; text: string; second: string; icon: string }[] = [
    { id: 'airline', text: say('{airline}'), second: 'booked with your airline', icon: 'ticket' },
    { id: 'planned', text: say('{planner}'), second: 'your own route, planned', icon: 'route-plane' },
    { id: 'free', text: 'Free flight', second: 'nothing booked or planned', icon: 'flight' },
  ];
  const nets = [{ id: 'online', text: [...network].length > LONGEST_CHOICE ? 'Online' : network, icon: 'globe' }, { id: 'offline', text: 'Offline', icon: 'power' }] as const;
  return { ways, way: kind, nets: kind === 'free' ? null : nets, net: online ? 'online' : 'offline' } as const;
}
/** The scenario after a choice in the head. `online` was chosen before a free flight hid it. */
export const flowFor = (now: ScenarioId, pick: { way?: FlightKind; net?: string }, online = false) => {
  const { kind, online: flown } = switchesOf(now), net = pick.net !== undefined ? pick.net === 'online' : kind === 'free' ? online : flown;
  return { picked: scenarioFor(pick.way ?? kind, net), online: net };
};

/** A flight that is open is on Fly: what it asks, or that it is there. */
export function openFlight(s: Snapshot): string | null {
  const status = live.status(s);
  if (!status || !['open', 'interrupted'].includes(status) || !(live.start(s) || live.active(s))) return null;
  return askQueue(s, null, null).current?.title ?? 'A flight is open';
}

/** What the rows of the apps say of newer versions goes by this: they are read again once it has changed. */
export const versionsOut = (s: Snapshot) => JSON.stringify([live.appUpdates(s), flightOpen(s)]);

const toAccount = (id: string, text: string): RowPress => ({ press: 'plg.toAccount', args: { plugin: id }, text, name: `${text}: ${nameOf(id)}` });
const toPlugins = (id: string, text: string, name: string): RowPress => ({ press: 'plg.toPlugins', args: { plugin: id }, text, name: `${text}: ${name}` });

/** "Where do I find it?" as a row that opens its steps. */
export function help(id: string, key: string, told: Pick<FlowTold, 'open'>, name = nameOf(id)): SettingRow[] {
  const found = findHelp(id), at = `${key}-where`;
  if (!found) return [];
  const link = findLink(found);
  return [{ key: at, label: '', steps: {
    press: { press: 'acct.where', args: { key: at }, text: 'Where do I find it?', name: `Where do I find it? ${name}`, opens: told.open.has(at) },
    list: found.steps, cant: found.cant, link: link && { ...link, page: [`help-${id}`] },
  } }];
}

/** Why a plugin does nothing, in a word after its name. */
/** What the client's plugin does after parking, by the choices it has itself. */
function afterParking(id: string, key: string, on: boolean, { catalogue }: FlowTold): SettingRow[] {
  const one = read.rows(catalogue).find((p) => p.id === id)?.settings?.find((x) => x.key === DISCONNECT_AFTER), value = typeof one?.value === 'string' ? one.value : null;
  if (!one) return [];
  const chosen = one.choices?.find((c) => c.value === value), row: SettingRow = { key: `${key}-disconnect`, label: one.label };
  if (one.canChange === false) return [{ ...row, state: chosen?.label, elsewhere: PC_ONLY }];
  const does = value === 'never' ? 'wayPoint disconnects only when you press.' : value === 'atStand' ? 'Parked with engines off. You have 10 s to stop it.' : chosen && 'Parked with engines off. A warning comes 2 minutes before.';
  return [{
    ...row, wide: true, note: on ? does && say(does) : 'Needs "Connect to the network".', ...(!on && { still: true }),
    control: { kind: 'box', press: 'flows.disconnectAfter', args: {}, value, hint: 'Choose', options: (one.choices ?? []).map((c) => ({ id: c.value, text: c.label })), close: 'Close', none: 'None fits' },
  }];
}

function outOf(id: string | undefined, { catalogue }: FlowTold): string {
  const p = read.rows(catalogue).find((one) => one.id === id);
  return !p ? 'no plugin' : p.state === 'failed' ? 'plugin not working' : 'plugin off';
}

/** An app of a plugin whose tick is off: that tick is its plugin's switch. */
const unticked = (view: SetupView, id: string) => id !== SIM && setup.tools(view).some((t) => t.id === id && t.found && !t.ticked);

/** What the switch of a step says: only what is saved. */
export function savedOf(view: SetupView, step: StepId | 'tracker'): boolean {
  switch (step) {
    case 'book': return setup.books(view) === true;
    case 'plan': return setup.makesPlan(view) === true && !setup.plannerInBrowser(view);
    case 'file': return setup.files(view) === true;
    case 'start': return setup.starting(view).on;
    case 'connect': return setup.client(view).on;
    case 'tracker': return setup.tracker(view).on;
    case 'report': return setup.tracker(view).on && setup.tracker(view).submit;
  }
}

/** What the network's client is up to with wayPoint's plugin in it. */
const clientSays = (view: SetupView): string | null => {
  const { on, state, older } = setup.client(view);
  if (!on && state === 'ready') return null;
  if (on && older) return say("{client} still runs wayPoint's older plugin. ATC messages start after its next start.");
  const said: Record<typeof state, string> = {
    ready: "wayPoint's plugin is in {client}.", nextStart: 'It works from the next start of {client}.', waits: '{client} is running: wayPoint changes its plugin once it has closed.',
    leftOut: 'This build of wayPoint holds no plugin for {client}.', notFound: "wayPoint can't find {client} on this PC. Install it first.",
    foreign: 'Another file of that name is in the plugins folder of {client}: wayPoint leaves it alone.', failed: "The plugins folder of {client} was not changed. wayPoint tries again by itself. If this stays, allow changes to that folder in Windows.",
  };
  return say(said[state]);
};

function stepOf(id: Exclude<StepId, 'start'>, told: FlowTold, lines: readonly FlowLine[]): FlowStep {
  const { s, view, scenario } = told, role = jobs[id], [icon, name] = words[id], at = `flow-${id}`;
  const own = lines.find((l) => roleOf(l.id) === role), line = id === 'report' ? lines.find((l) => l.id === 'report') : own;
  const base: FlowStep = { id, icon, name, by: say(`{${role}}`), on: false, notes: [], says: [], rows: [] };
  // Its plugin does nothing: the step keeps its place and is the pilot's. What is saved for it is not touched.
  if (!line || line.pluginOut || (own && unticked(view, own.id))) {
    const plugin = own?.id ?? '', called = own ? nameOf(own.id) : plain[role];
    return { ...base, by: `${own ? called : say(`{${role}}`)}, ${outOf(own?.id, told)}`, wire: 'plg.off', link: toPlugins(plugin, 'Plugins', `${called}, for ${name.toLowerCase()}`), says: line?.does ? [ended(line.does)] : ['You do this step yourself.'] };
  }
  const saved = savedOf(view, id), planner = lines.find((l) => roleOf(l.id) === 'planner'), notes = line.trouble && line.trouble !== line.does ? [ended(line.trouble)] : [];
  // Nothing of a flight is known without its plan. What is saved can be changed all the same.
  const planless = id !== 'plan' && planner?.pluginOut && saved && (id === 'connect' || !line.byWayPoint) ? planner : undefined, does = saved && !planless && line.state !== 'missing';
  if (planless) notes.push(`It needs ${nameOf(planless.id)}, which is off.`);
  const toPlanner: SettingRow[] = planless ? [{ key: `${at}-planner`, label: nameOf(planless.id), state: outOf(planless.id, told), control: { kind: 'button', ...toPlugins(planless.id, 'Plugins', `${nameOf(planless.id)}, for ${name.toLowerCase()}`) } }] : [];
  if (id === 'connect' || id === 'report') {
    const missing = line.state === 'missing', state = missing ? NOT_FOUND : undefined;
    if (id === 'connect') {
      const says = [say('wayPoint connects {client} on stand, once your flight plan is on {network}. It waits a few seconds, so you can stop it.'), say('Off: you press Connect in {client}.')], now = clientSays(view);
      return { ...base, on: saved, does, state, notes, says: now ? [...says, now] : says, rows: [...toPlanner, ...afterParking(line.id, at, saved, told), ...help(line.id, at, told)] };
    }
    const handles = setup.tracker(view).on;
    return {
      ...base, by: does ? say('wayPoint submits it in {tracker}') : 'You press Submit', on: saved, does, still: !handles, state, notes, says: handles ? [] : ['wayPoint sends the report only while it handles the flight there.'],
      rows: [
        ...toPlanner,
        { key: `${at}-handle`, label: say('Handle the flight in {tracker}'), note: say('On: wayPoint starts the flight in {tracker} and completes it on stand. Off: you do these there.'), more: own && own.does !== 'wayPoint handles it' ? ended(own.does) : undefined,
          control: { kind: 'switch', press: 'flows.switch', args: { does: 'tracker' }, name: say('Handle the flight in {tracker}'), on: handles } },
        ...(missing && own ? help(own.id, at, told) : []),
      ],
    };
  }
  // The three services: an account each.
  const session = id === 'file' && !live.files(s) ? undefined : live.sessions(s)?.[line.id as keyof NonNullable<Snapshot['sessions']>], none = line.state === 'notSetUp', out = !none && session === 'signedOut';
  const seen = session === 'checking' && told.lost ? 'cantTell' : session, account = none ? 'Not set up' : seen ? signed[seen] : 'Saved';
  // One way to the account at a time: where the line of the step leads there, its rows only say how it stands, or nothing more.
  const signIn = toAccount(line.id, 'Sign in'), leads = none || (id === 'plan' && switchesOf(scenario).kind !== 'airline' && setup.plannerInBrowser(view));
  const rows: SettingRow[] = [...toPlanner, ...(none ? [] : [{ key: accountOf(id), label: 'Account', ...(leads ? { state: account } : { control: { kind: 'button' as const, ...(out ? signIn : toAccount(line.id, account)) } }) }])];
  const state: Mark | undefined = none ? { text: 'Not set up', tone: 'caution' } : seen === 'signedOut' ? { text: signed.signedOut, tone: 'caution' } : seen === 'checking' || seen === 'cantTell' ? { text: signed[seen] } : undefined;
  const drawn: FlowStep = { ...base, state, notes, rows, ...(out && !leads && { fix: signIn }) };
  if (none) return { ...drawn, link: toAccount(line.id, 'Set up'), says: [ended(line.does)] };
  switch (id) {
    case 'book': {
      const brings = say("wayPoint reads your airport and flights, and books when you press Dispatch. {airline}'s rules don't allow unauthorised automated access. wayPoint has no approval from them yet, so your account could be affected.");
      // Read before it is switched on; then it is in the opened step.
      return { ...drawn, on: saved, does, notes: saved ? notes : [...notes, brings], says: [...(saved ? [brings] : []), 'Off: you choose the flight and book it yourself, in a window of wayPoint.'] };
    }
    case 'plan':
      // The plan of an airline's flight is made at its site, or by the pilot.
      if (switchesOf(scenario).kind === 'airline') return { ...drawn, on: line.byWayPoint, word: line.byWayPoint ? 'By itself' : 'Yours', says: [ended(line.does)] };
      if (setup.plannerInBrowser(view)) return { ...drawn, link: toAccount(line.id, 'Your browser'), says: [ended(line.does), 'That is set in its account.'] };
      return { ...drawn, on: saved, says: [say('On: wayPoint fills in {planner}, checks the values and generates the plan once. Off: you generate it there.')] };
    case 'file':
      return { ...drawn, on: saved, does, says: [ended(line.does), saved ? say('Off: you file on {network} yourself.') : 'On: wayPoint files it after you press Dispatch, once every value matches.'] };
  }
}

/** The switch for apps that run as administrator. It is the PC's alone. */
const closesAdministrators = (view: SetupView, key = ADMINISTRATORS): SettingRow => ({ key, label: 'Also close apps that run as administrator', note: 'Windows asks you once each time.',
  control: { kind: 'switch', press: 'flows.closing.administrator', args: {}, name: 'Also close apps that run as administrator', on: setup.closesAdministrators(view) === true } });

/** The apps in the order they start, then those that were found and are off. */
function appsOf(told: FlowTold, lines: readonly FlowLine[]): FlowApp[] {
  const { s, view, place, tablet, lost } = told, starting = setup.starting(view), closing = setup.closing(view), groups = setup.apps(view) ?? [], canChange = place === 'pc' && !tablet && setup.appsHere(view) === true;
  const rowOf = new Map(groups.flatMap((g) => g.apps.map((a) => [a.id, { ...a, group: g.id }] as const)));
  const placed = lines.filter((l) => l.place), left = new Map(lost ? [] : live.closingTools(s)?.filter((t) => t.state !== 'closing').map((t) => [t.id, leftOpenReason(t, live.closesAdministrators(s) === true)] as const));
  const orders = canChange && placed.length > 1;
  const wayOf = (line: FlowLine, name: string): FlowApp['way'] => {
    if (!orders || (line.place !== 'before' && line.place !== 'after')) return null;
    const at = placed.indexOf(line), step = (by: -1 | 1) => { const next = placed[at + by]; return !next ? null : next.place === 'sim' ? `${name} ${by < 0 ? 'before' : 'after'} MSFS` : `${name} ${by < 0 ? 'earlier' : 'later'}`; };
    return { earlier: step(-1), later: step(1) };
  };
  const closes = (id: string, name: string): SettingRow[] => {
    const tick = !tablet && closing.on ? closing.tools.find((t) => t.id === id) : undefined;
    return tick ? [{ key: `app-${id}-close`, label: 'Close it when MSFS closes', control: { kind: 'switch', press: 'flows.startTool.close', args: { id }, name: `Close ${name} when MSFS closes`, on: tick.close } }] : [];
  };
  /** What wayPoint starts and closes by its own rules. It goes by these ticks also while the plugin is out, or the file is not found. */
  const ticks = (id: string, name: string): SettingRow[] => {
    const tick = !tablet && starting.on ? starting.tools.find((t) => t.id === id) : undefined;
    return [...(tick ? [{ key: `app-${id}-start`, label: 'Start it', control: { kind: 'switch', press: 'flows.startTool.start', args: { id }, name: `Start ${name}`, on: tick.start } }] satisfies SettingRow[] : []), ...closes(id, name)];
  };
  const locate = (id: string, name: string): SettingRow[] => (canChange ? [{ key: `app-${id}-locate`, label: running.missing, control: { kind: 'button', press: 'flows.add.open', args: {}, text: 'Locate', name: `Locate ${name}` } }] : []);
  // While a flight is open nothing is said of a newer one, also before the setup is read again.
  const verdictOf = (a: AppRow | undefined) => (told.noVersions || flightOpen(s) ? undefined : a?.verdict);
  const outOfApp = (a: AppRow | undefined): Mark | undefined => (verdictOf(a) === 'newer' && a!.newest ? { text: `${a!.newest} is out` } : undefined);
  /** The installed version, and what there is to say of a newer one. Nothing of one whose file is gone. */
  const version = (a: AppRow | undefined, name: string): SettingRow[] => {
    if (!canChange || told.noVersions || !a || a.state === 'missing') return [];
    const { id, version: installed, newest, page } = a, verdict = verdictOf(a), key = `app-${id}-version`, row: SettingRow = { key, label: 'Version', state: installed };
    if ((verdict === 'newer' || verdict === 'leftOut') && newest) {
      const out = `${newest} is out. wayPoint does not install it.`, itself = a.saysItself && (a.saysItself === 'asksAtStart' ? `${name} asks about it when it starts.` : `${name} shows it by itself.`);
      return [{
        ...row,
        // An address of the web alone is a link: anything else would run in the page.
        ...(page && /^https:\/\//i.test(page) && { under: [{ key: `${key}-page`, label: '', outs: [{ url: page, words: a.project ? 'Open its project on GitHub' : `Open ${name}'s page`, press: 'flows.app.page' }] }] }),
        ...(verdict === 'leftOut' ? { note: out } : {
          note: itself ? `${out} ${itself}` : out,
          // wayPoint starts it only while its file is the approved one, else it asks. Its own five have no such check, and what the sim starts wayPoint does not start.
          more: a.on && !a.tool && a.state !== 'startedBySim' ? 'After an update wayPoint asks once before it starts it again: its file has changed.' : undefined,
          control: { kind: 'button', press: 'flows.app.skip', args: { id }, text: 'Not this version', name: `Not this version: ${name} ${newest}` },
        }),
      }];
    }
    if (a.unmatched && !flightOpen(s)) return [{ ...row, state: installed ?? 'not read', note: "wayPoint can't compare this project's versions with the app's." }];
    if (verdict === 'cantTell' && a.unread) return [{ ...row, state: installed ?? 'not read', note: installed ? 'Not known if a newer version is out.' : undefined }];
    return installed ? [{ ...row, note: verdict === 'same' ? 'No newer version is out.' : undefined }] : [];
  };
  /** One weather app at a time. */
  const swap = (): SettingRow[] => {
    const all = (groups.find((g) => g.id === 'weather')?.apps ?? []).filter((a) => a.state !== 'missing'), sky = starting.on ? starting.tools.find((t) => roleOf(t.id) === 'weather' && t.start)?.id : undefined;
    return [{ key: 'app-weather', label: 'Weather app', wide: true, note: 'wayPoint starts the one you choose; the others are switched off.', control: {
      kind: 'box', press: 'flows.swap', args: {}, value: sky ?? all.find((a) => !a.tool && a.on)?.id ?? 'none', hint: 'Choose', close: 'Close', none: 'None fits',
      options: [...all.map((a) => ({ id: a.id, text: a.tool ? nameOf(a.id) : a.name })), { id: 'none', text: 'Start none' }],
    } }];
  };
  const mine = (a: AppRow & { group: string }): FlowApp => {
    const { id, name } = a, at = `app-${id}`, missing = a.state === 'missing';
    const base: FlowApp = { id, name, on: a.on, state: missing ? NOT_FOUND : outOfApp(a), notes: [], way: null, says: missing && canChange ? [] : runs(a), rows: [] };
    if (!canChange) return { ...base, word: a.on ? 'On' : 'Off', says: [...base.says, ON_THE_PC] };
    return { ...base, press: 'flows.app.on', rows: [
      ...version(a, name),
      ...(missing ? locate(id, name) : []),
      ...(a.on ? [
        { key: `${at}-moment`, label: 'When it starts', wide: true, control: { kind: 'box', press: 'flows.app.moment', args: { id }, value: a.moment, hint: 'Choose', options: moments, close: 'Close', none: 'None fits' } },
        { key: `${at}-close`, label: 'Close it when MSFS closes', control: { kind: 'switch', press: 'flows.app.close', args: { id }, name: `Close ${name} when MSFS closes`, on: a.close } },
        ...(a.options !== undefined ? [{ key: `${at}-options`, label: 'Start options', wide: true,
          note: `Words this app needs after its name. Most apps need none. Example: ${OPTIONS_EXAMPLE.app}'s ${OPTIONS_EXAMPLE.file} needs ${OPTIONS_EXAMPLE.needs} here, and starts before MSFS.`,
          control: { kind: 'field', press: 'flows.app.options', args: { id }, type: 'text', value: a.options, text: 'Save', name: `Save: start options of ${name}`, check: (typed: string) => ({ value: typed.trim() }) } }] satisfies SettingRow[] : []),
      ] satisfies SettingRow[] : []),
      // The field never stands without its note: it tells what the request shows. A core before the project says nothing of one.
      ...(a.group === 'own' && a.project !== undefined && !told.noVersions ? [{ key: `${at}-project`, label: 'Its project on GitHub', wide: true,
        note: 'For newer versions. wayPoint asks GitHub about this project once a day. GitHub sees that this PC follows it. Empty: nothing is asked.',
        control: { kind: 'field', press: 'flows.app.project', args: { id }, type: 'text', value: a.project, hint: 'owner/project', text: 'Save', name: `Save: project of ${name} on GitHub`, check: (typed: string) => ({ value: typed.trim() }) } }] satisfies SettingRow[] : []),
      ...(a.group === 'own' ? [{ key: `${at}-forget`, label: 'Added by you', note: a.on ? 'Off: it leaves every flow. wayPoint keeps its options and the file you approved.' : undefined,
        control: { kind: 'button', press: 'flows.app.forget', args: { id, name }, text: 'Forget this app', name: `Forget this app: ${name}` } }] satisfies SettingRow[] : []),
    ] };
  };
  const tool = (line: FlowLine): FlowApp => {
    const { id } = line, name = nameOf(id), role = roleOf(id), missing = line.state === 'missing', found = rowOf.get(id);
    const base: FlowApp = { id, name, on: false, state: missing ? (line.pluginOut ? undefined : NOT_FOUND) : outOfApp(found), notes: [], way: wayOf(line, name), says: found && !missing ? runs(found) : [], rows: [] };
    if (line.pluginOut) return { ...base, state: { text: outOf(id, told), wire: 'plg.off' }, link: toPlugins(id, 'Plugins', name), says: line.does ? [ended(line.does)] : [], rows: [...version(found, name), ...ticks(id, name)] };
    if (!missing && unticked(view, id)) return { ...base, state: { text: outOf(id, told), wire: 'plg.off' }, link: toPlugins(id, 'Plugins', name), says: [], rows: [...version(found, name), ...ticks(id, name)] };
    if (missing) return { ...base, word: 'Not started', rows: [...locate(id, name), ...ticks(id, name), ...(role === 'client' || role === 'tracker' ? help(id, `app-${id}`, told) : [])] };
    // It comes with the sim: nobody starts it.
    if (!line.place) return { ...base, word: 'With the sim', says: [...base.says, ended(line.does)], rows: [...version(found, name), ...closes(id, name)] };
    const on = role === 'tracker' ? !!starting.tools.find((t) => t.id === id)?.start && starting.on : line.control?.on === true;
    const rows = [...version(found, name), ...(line.control?.kind === 'swap' && canChange ? swap() : []), ...closes(id, name)];
    return tablet ? { ...base, on, word: on ? 'On' : 'Off', says: [...base.says, ON_THE_PC] } : { ...base, on, press: 'flows.startTool.start', rows };
  };

  const listed = lines.filter((l) => l.place || l.group || ['handling', 'loading', 'weather'].includes(roleOf(l.id) ?? ''));
  const out = listed.map((line): FlowApp => {
    const row = rowOf.get(line.id), side = line.place ?? (line.group ? 'with' : roleOf(line.id) === 'weather' ? 'after' : 'sim');
    const app = row && !row.tool ? { ...mine(row), way: wayOf(line, row.name) } : tool(line);
    const why = left.get(line.id);
    // The core says of an app of the pilot's own when it stands on the wrong side of the sim.
    const wrongSide = line.group && line.place && /MSFS/.test(line.does) ? [ended(line.does)] : [];
    const says = why === AS_ADMINISTRATOR ? app.says.filter((said) => said !== RUNS_AS_ADMINISTRATOR) : app.says;
    return { ...app, says, part: partOf[side], rows: why === AS_ADMINISTRATOR && place === 'pc' && !tablet ? [closesAdministrators(view, `app-${line.id}-administrator`), ...app.rows] : app.rows, notes: [...wrongSide, ...(line.trouble && line.trouble !== line.does ? [ended(line.trouble)] : []), ...(why ? [`Still open: ${why}.`] : [])] };
  });
  const there = new Set(listed.map((l) => l.id)), off = [...rowOf.values()].filter((a) => !a.tool && !a.on && !there.has(a.id)).map((a): FlowApp => ({ ...mine(a), part: partOf.off }));
  // The word stands over the first of its part alone.
  return [...out, ...off].map((app, i, all) => ({ ...app, part: app.part === all[i - 1]?.part ? undefined : app.part }));
}

/** What stands under the list: the order, closing, and what is to know of the apps. */
function underApps(told: FlowTold, lines: readonly FlowLine[]): { says: string[]; rows: SettingRow[] } {
  const { view, place, tablet } = told, starting = setup.starting(view), closing = setup.closing(view);
  if (tablet) return { says: ['The apps wayPoint starts and closes, and their order, are set on the PC.'], rows: [] };
  const all = (setup.apps(view) ?? []).flatMap((g) => g.apps), both = SAME_HARDWARE.map(([id, name]) => all.find((a) => a.on && (a.id === id || a.name === name))?.name);
  const says = [
    ...((starting.on && !starting.tools.length) || (closing.on && !closing.tools.length) ? ['None of your apps was found and ticked at the first start.'] : []),
    ...(both.every((name) => name) ? [`${both[0]} and ${both[1]} are both on. They drive the same hardware, so one is usually enough.`] : []),
    ...(setup.simListRead(view) === false ? ["wayPoint doesn't know which apps the sim starts itself: its start list was not read."] : []),
  ];
  const orders = lines.filter((l) => l.place).length > 1, own = setup.suggestedOrder(view) === false;
  // An app of the pilot's own list goes by its own switch alone. The core's own tools go by both, and theirs is not shown while this one is off.
  const byItself = all.some((a) => a.on && !a.tool) ? 'Off: apps from your own list still close by their own switch.' : undefined;
  const rows: SettingRow[] = [{ key: 'flow-closing', label: 'Close my apps when MSFS closes', note: byItself, control: { kind: 'switch', press: 'flows.closing', args: {}, name: 'Close my apps when MSFS closes', on: closing.on } },
    ...(place === 'pc' ? [closesAdministrators(view)] : [])];
  if (!orders) return { says, rows };
  if (place !== 'pc' || !setup.appsHere(view)) return { says: [...says, 'The start order can be changed only on the PC.'], rows };
  return { says, rows: [...rows, {
    key: 'flow-order', label: own ? 'This is your own order' : 'This is the order wayPoint suggests', note: 'It is the same in every flow.',
    control: own ? { kind: 'button', press: 'flows.suggested', args: {}, text: 'Use the suggested order' } : undefined,
  }] };
}

function startOf(told: FlowTold, lines: readonly FlowLine[]): FlowStep {
  const { view, tablet } = told, [icon, name] = words.start, apps = appsOf(told, lines), missing = new Set(lines.filter((l) => l.state === 'missing').map((l) => l.id)),
    // One that is missing while its plugin is off says that it is off, and is not found all the same.
    found = apps.filter((a) => a.state?.text !== NOT_FOUND.text && !missing.has(a.id)), on = savedOf(view, 'start');
  return { id: 'start', icon, name, by: `${found.filter((a) => a.on).length} on, ${found.length} found`, on, word: tablet ? (on ? 'On' : 'Off') : undefined, notes: [], apps, ...underApps(told, lines) };
}

/** The key for the real flights has its place in Accounts; here it is said what it does. */
function realFlight(told: FlowTold, lines: readonly FlowLine[]): SettingRow[] {
  const line = lines.find((l) => roleOf(l.id) === 'realFlights');
  if (!line) return [];
  const key = setup.trafficEnding(told.view), text = line.state !== 'account' ? (told.place === 'pc' && !told.tablet ? 'Add key' : 'No key') : key ? `Key, ending ${key}` : 'Key saved';
  return [{ key: 'flow-real', label: 'The real flight on your route', state: line.pluginOut ? `${nameOf(line.id)}, ${outOf(line.id, told)}` : nameOf(line.id), note: ended(line.does),
    control: { kind: 'button', ...(line.pluginOut ? toPlugins(line.id, 'Plugins', nameOf(line.id)) : toAccount(line.id, text)) } }];
}

const small = (text: string) => text[0].toLowerCase() + text.slice(1);

/** The flow that is looked at. */
export function flowOf(told: FlowTold): Flow {
  const { view, scenario } = told, { kind, online } = switchesOf(scenario), lines = setup.flows(view)?.[scenario] ?? [];
  const has: Record<StepId, boolean> = { book: kind === 'airline', plan: kind !== 'free', file: online, start: true, connect: online, report: kind === 'airline' };
  const steps = (Object.keys(words) as StepId[]).filter((id) => has[id]).map((id) => (id === 'start' ? startOf(told, lines) : stepOf(id, told, lines)));
  const yours = steps.filter((step) => !(step.does ?? step.on)).map((step) => small(step.name)), at = setup.featuredAt(view);
  return {
    does: String(steps.length - yours.length), of: `of ${steps.length} ${steps.length === 1 ? 'step' : 'steps'}`, yours: yours.length ? `Yours: ${yours.join(', ')}.` : 'You only press Dispatch.',
    flown: at && setup.featured(view) === scenario ? `Last flown ${shortDate(at)}.` : undefined, steps, after: realFlight(told, lines),
  };
}

const DRIVES: Record<string, [step: StepId, row?: string]> = {
  makePlan: ['plan'], book: ['book'], file: ['file'], connect: ['connect'], handle: ['report', 'flow-report-handle'], submit: ['report'], start: ['start'], close: ['start', 'flow-closing'], closeAdministrators: ['start', ADMINISTRATORS],
};
/** The switch that a damaged settings file has left off. Nothing where this flow does not have it: another one's is not pointed at. */
export function switchAt(flow: Flow, id: string): { step?: StepId; app?: string; row?: string } {
  const [step, row] = DRIVES[id] ?? [], at = flow.steps.find((one) => one.id === step);
  if (!step) return lineAt(flow, id);
  return !at || (row ? !at.rows.some((one) => one.key === row) : !!at.word || !!at.link) ? {} : { step, row };
}

/** Where a plugin's line is on this page: its step, and its row among the apps. */
export function lineAt(flow: Flow, id: string): { step?: StepId; app?: string; row?: string } {
  const role = roleOf(id), step = (Object.keys(jobs) as (keyof typeof jobs)[]).find((one) => jobs[one] === role);
  if (step && flow.steps.some((one) => one.id === step)) return { step };
  if (role === 'realFlights') return { row: 'flow-real' };
  const at = appAt(flow, id);
  return at.app ? at : {};
}
/** An app in "Start your apps", also one that has a step of its own. The step alone where the app is not in it. */
export function appAt(flow: Flow, id: string): { step?: StepId; app?: string; row?: string } {
  const start = flow.steps.find((one) => one.id === 'start');
  return start ? { step: 'start', ...(start.apps?.some((one) => one.id === id) && { app: id }) } : {};
}
