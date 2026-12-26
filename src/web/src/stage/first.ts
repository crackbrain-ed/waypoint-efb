// The first start as data: its five stops, the questions at each of them, and the apps that were found. Every field and answer of the first
// run before it has its place at one of the stops.
import { findHelp, PIN } from '../findHelp.ts';
import { SCENARIO } from '../oldNames.ts';
import { doneRows, proofLine, waitingWords } from '../setup.ts';
import type { PluginCatalogue, SetupView, Snapshot } from '../state.ts';
import { roleOf, SIM, toolNames, toolOf, toolsOf, withRole, type Role } from '../tools.ts';
import { hasPlan, isAirline, isOnline, scenarioName } from '../viewModel.ts';
import { calledFor, nameOf, plain, say } from '../wire/names.ts';
import { plugins, setup } from '../wire/select.ts';
import { flowOf, help, type FlowApp } from './flows.ts';
import { settingsUnread, type SettingRow } from './settings.ts';

export type StopId = 'pc' | 'you' | 'planner' | 'network' | 'phone';
/** One question. A stop has one or more of them. */
export type Question = 'apps' | 'name' | 'ways' | 'airline' | 'planner' | 'network' | 'history' | 'pin';
export type FieldId = 'name' | 'airline' | 'planner' | 'network';
const stopOf: Record<Question, StopId> = { apps: 'pc', name: 'you', ways: 'you', airline: 'you', planner: 'planner', network: 'network', history: 'network', pin: 'phone' };
const icons: Record<StopId, string> = { pc: 'search', you: 'id-card', planner: 'route-plane', network: 'globe', phone: 'lock' };
/** A longer name has no room under its stop on a phone. */
const LONGEST = 10;

/** Without a name "your {planner} name" is "your planner name": the plain word has an article, and there is no room for one here. */
const told = (sentence: string) => say(sentence.replace(/\b(your )\{(\w+)\}/gi, (whole, your: string, role: Role) => (calledFor(role) === plain[role] ? your + role : whole)));
const stopName = (role: 'planner' | 'network', word: string) => { const name = calledFor(role); return name === plain[role] || [...name].length > LONGEST ? word : name; };

/** What the pilot is asked, by the ways to fly that are saved. Where the core tells no name, as on a phone, it is not asked for. */
export function questionsOf(view: SetupView): Question[] {
  const ways = setup.scenarios(view), named = setup.callMe(view) !== undefined;
  return ['apps', ...(named ? ['name'] as const : []), 'ways', ...(ways.some(isAirline) ? ['airline'] as const : []), ...(ways.some(hasPlan) ? ['planner'] as const : []),
    ...(ways.some(isOnline) ? ['network'] as const : []), ...(ways.some(isOnline) && setup.network(view) === 'saved' ? ['history'] as const : []), 'pin'];
}

/** The question that follows. The last one has none: the first start ends there. */
export function follows(view: SetupView, at: Question): Question | null {
  const all = questionsOf(view);
  return all[all.indexOf(at) + 1] ?? null;
}
export const lastSays = (at: Question) => (at === 'pin' ? 'Done' : 'Next');

export interface Stop { id: StopId; icon: string; name: string; state: 'done' | 'at' | 'ahead' | 'skipped'; note: string | null; /** Where a press on it leads. */ to: Question | null }
/** The five stops. One that no way to fly needs is left out once that is known. */
export function stopsOf(view: SetupView, at: Question, pinSet: boolean): Stop[] {
  const all = questionsOf(view), here = all.indexOf(at), names: Record<StopId, string> = { pc: 'This PC', you: 'You', planner: stopName('planner', 'Planner'), network: stopName('network', 'Network'), phone: 'Phone' };
  const known = here > all.indexOf('ways') || setup.scenarios(view).length > 0;
  return (Object.keys(names) as StopId[]).flatMap((id): Stop[] => {
    const first = all.findIndex((q) => stopOf[q] === id), base = { id, icon: icons[id], name: names[id] };
    if (first < 0) return known ? [] : [{ ...base, state: 'ahead', note: null, to: null }];
    const saved = id === 'planner' ? setup.planner(view) : id === 'network' ? setup.network(view) : null;
    const note = id === 'phone' ? (pinSet ? 'On' : null) : saved === 'saved' ? 'Saved' : saved === 'skipped' ? 'Skipped' : null;
    if (stopOf[at] === id) return [{ ...base, state: 'at', note, to: null }];
    return [{ ...base, state: first > here ? 'ahead' : saved === 'skipped' ? 'skipped' : 'done', note, to: first < here ? all[first] : null }];
  });
}
/** The line in one sentence. */
export const lineSays = (stops: readonly Stop[]) => { const at = stops.findIndex((s) => s.state === 'at'); return `Stop ${at + 1} of ${stops.length}: ${stops[at].name}`; };
export const stopSays = ({ name, note }: Stop) => `Back to ${name}${note ? `, ${note.toLowerCase()}` : ''}`;

// ---- The apps

const found = (view: SetupView) => setup.detected(view).filter((d) => d.found);
/** What is ticked where nobody has chosen yet: every app that was found, as the first run has always done. */
export const ticksOf = (view: SetupView): string[] => (view.toolsChosen ? setup.tools(view).filter((t) => t.ticked) : found(view)).map((t) => t.id);

/** The ticks with one app used or not: every other one keeps what it has. */
export const usedWith = (view: SetupView, app: string, on: boolean): string[] => [...ticksOf(view).filter((id) => id !== app), ...(on ? [app] : [])];

const WITH_SIM: readonly (Role | undefined)[] = ['handling', 'loading'];
const comesWithSim = (id: string) => WITH_SIM.includes(roleOf(id));
/** The apps that come with the sim stand right after it, as the core has them, whether they are used or not: a press moves no row. */
function afterSim<Line extends { id: string }>(lines: readonly Line[]): Line[] {
  const rest = lines.filter((line) => !comesWithSim(line.id)), at = rest.findIndex((line) => line.id === SIM) + 1 || rest.length;
  return [...rest.slice(0, at), ...WITH_SIM.flatMap((role) => lines.filter((line) => roleOf(line.id) === role)), ...rest.slice(at)];
}

/** Before a choice the core tells every tick as off. What it will do once the found apps are ticked is shown in its place. */
export function asFound(view: SetupView): SetupView {
  const there = found(view).map((d) => d.id), all = view.flows?.[SCENARIO.airlineOnline] ?? [];
  const withFlow = (lines: typeof all) => ({ ...view.flows, [SCENARIO.airlineOnline]: afterSim(lines) }) as SetupView['flows'];
  // The core has no line for one that comes with the sim and is not ticked.
  const lineOf = (id: string): (typeof all)[number] => ({ id, name: nameOf(id), does: 'It starts with the sim', byWayPoint: false, state: 'found', control: null, group: null, place: null });
  const unlisted = there.filter((id) => !all.some((line) => line.id === id));
  if (view.toolsChosen) return { ...view, flows: withFlow([...all, ...unlisted.filter(comesWithSim).map(lineOf)]) };
  const lines = all.map((line) => (there.includes(line.id) && line.place && line.control ? { ...line, control: { ...line.control, on: true } } : line));
  return {
    ...view, tools: there.map((id) => ({ id, found: true, ticked: true })) as SetupView['tools'], flows: withFlow([...lines, ...unlisted.map(lineOf)]),
    starting: { ...view.starting, tools: lines.filter((line) => line.place && there.includes(line.id)).map((line) => ({ id: line.id, start: true })) },
  };
}

export interface FirstTold { s: Snapshot; view: SetupView; catalogue: PluginCatalogue; lost: boolean; place: 'pc' | 'device'; tablet: boolean; open: ReadonlySet<string> }
/** Whether wayPoint uses an app that comes with the sim: nobody starts it, so its switch is that of Plugins, and where Plugins has none there is none here. */
const usable = ({ s, catalogue }: FirstTold, view: SetupView, id: string) => comesWithSim(id) && found(view).some((d) => d.id === id) && !settingsUnread(s) && plugins.rows(catalogue).some((p) => p.id === id && p.ticked !== undefined);

/** The apps that are on this PC, each as Flows has it, with what it does for a flight. They have no order here. */
export function appsOf(at: FirstTold): FlowApp[] {
  const view = asFound(at.view), all = flowOf({ ...at, view, scenario: SCENARIO.airlineOnline }).steps.find((step) => step.id === 'start')?.apps ?? [], seen = found(view);
  // One that comes with the sim and is not ticked is here for its switch: without one it is left out, as Flows does.
  const idle = (id: string) => comesWithSim(id) && !setup.tools(view).some((t) => t.id === id && t.ticked) && !usable(at, view, id);
  return all.filter((app) => app.state?.text !== 'Not found' && !idle(app.id)).map((app) => {
    const via = seen.find((d) => d.id === app.id)?.via, does = roleOf(app.id) || app.id === SIM ? toolOf(app.id).benefit : '';
    const ticked = setup.tools(view).some((t) => t.id === app.id && t.ticked);
    if (usable(at, view, app.id)) return { ...app, on: ticked, state: (ticked && app.state) || { text: 'With the sim' }, word: undefined, press: 'plg.use.app', switchName: `Use ${app.name}`, link: undefined, part: undefined, way: null, says: [...(does ? [does] : []), ...app.says] };
    // Unticked by another page: its switch ticks it again. What leads to Settings waits until the first start is over.
    const off = !at.tablet && seen.some((d) => d.id === app.id) && !ticked;
    return { ...app, ...(off && { state: undefined, press: 'first.save.tools' as const }), link: undefined, part: undefined, way: null, says: [...(does ? [does] : []), ...app.says, ...(via && app.word !== 'With the sim' ? [`Found: ${via}.`] : [])] };
  });
}

// ---- The questions

export interface Asked { title: string; says?: string; hint?: string; under: string[] }
const without = (view: SetupView, needs: (id: string) => boolean) => `${waitingWords(setup.scenarios(view).filter(needs))} ask for it before the first flight. You can add it any time in Settings, under Accounts.`;

const countOf = (apps: number) => (apps === 1 ? '1 app found' : `${apps} apps found`);

/** What the account is for: it stands beside what Skip means. */
const brings = (role: Role) => { const text = roleOf(withRole(role)) === role ? toolOf(withRole(role)).benefit : ''; return text ? [`What you get: ${text}`] : []; };
/** Fuel and boarding, once there are an app for each and both are ticked. */
const loaderOf = (view: SetupView) => { const row = doneRows(asFound(view)).find((r) => r.key === 'loading'); return row ? [`Fuel and boarding: ${row.meta}.`] : []; };

/** There is nothing to find for a new PIN: where it is asked, and the way on without it, stand there as they are. */
const pinSays = () => { const { steps, cant } = findHelp(PIN)!; return [steps[1], cant]; };

/** `list`: whether the apps could be listed. Without a list nothing is said of how many there are. */
export function askedOf(question: Question, view: SetupView, at: { apps: number; list: 'read' | 'reading' | 'failed'; looking: boolean; pinSet: boolean; here: boolean }): Asked {
  switch (question) {
    case 'apps': return at.list === 'reading' ? { title: 'Reading your apps', says: 'You can go on while wayPoint reads.', under: [] }
      : at.list === 'failed' ? { title: "Can't tell which apps are here", says: 'You can go on. Flows has this list too.', under: [] } : {
      title: at.apps ? (at.looking ? `${countOf(at.apps)} so far` : countOf(at.apps)) : at.looking ? 'No app found yet' : 'No app found',
      says: at.apps ? 'Which ones should wayPoint start for you?' : at.looking ? 'You can go on while wayPoint looks.' : at.here ? 'Add one here, or go on without it. Flows has this list too.' : 'Apps are added on the PC, in Flows.', under: loaderOf(view),
    };
    case 'name': return { title: 'What should wayPoint call you?', says: 'It says hello with it. It stays on this PC.', hint: 'a first name, or nothing', under: [] };
    case 'ways': return { title: 'How do you fly?', says: 'Pick any. wayPoint asks next only for what they need.', under: [] };
    case 'airline': return {
      title: "Your airline's site", says: say('Its address, from the address bar of your browser.'), hint: 'https://',
      under: ['You sign in once, in a window of wayPoint. wayPoint never sees your password. If you fly for several airlines, Settings lists them once you are signed in.', ...brings('airline'), without(view, isAirline)],
    };
    case 'planner': return { title: told('Your {planner} name'), says: 'Or the pilot ID of your account there. No password.', hint: 'as you sign in there', under: ['wayPoint reads your latest plan once, to show it is yours.', ...brings('planner'), without(view, hasPlan)] };
    case 'network': return { title: told('Your {network} ID'), says: say('The number you sign in to {network} with. No password.'), hint: 'a number', under: ['wayPoint reads public data for it.', ...brings('network'), without(view, isOnline)] };
    case 'history': return { title: 'Your past flights', under: [] };
    case 'pin': return !at.here ? { title: 'A PIN', says: 'It is set on the PC, in Settings, under Phone and tablet.', under: [] }
      : at.pinSet ? { title: 'The PIN is on', says: 'Change it any time in Settings, under Phone and tablet.', under: [] }
      : { title: 'A PIN', says: 'Only if you want wayPoint on a phone or tablet.', under: pinSays() };
  }
}

/** The core's own rule. */
const isNetworkId = (typed: string) => /^[0-9]{1,10}$/.test(typed);
const roles = { planner: 'planner', network: 'network', airline: 'airline' } as const;
/** "Where do I find it?" for a field of a service. */
export const whereOf = (question: Question, open: ReadonlySet<string>): SettingRow[] => (question in roles ? help(withRole(roles[question as keyof typeof roles]), `first-${question}`, { open }) : []);

/** What is saved for a field. */
export const savedIn = (view: SetupView, field: FieldId): string => ({ name: setup.callMe, airline: setup.airlineSite, planner: setup.plannerName, network: setup.networkId })[field](view) ?? '';
/** The ways to fly that are saved, and whether wayPoint books. */
export const waysIn = (view: SetupView) => setup.scenarios(view);
export const booksIn = (view: SetupView) => setup.books(view) === true;
/** Why what was typed is not sent. The core looks at everything else. */
export const wrongIn = (field: FieldId, typed: string): string | null => (field === 'network' && typed && !isNetworkId(typed) ? say('Digits only: the number you sign in to {network} with.') : null);
/** What the planner said to the saved name: its latest plan, or why there is none. */
export const proofOf = (view: SetupView): { ok: boolean; text: string } | null => proofLine(view);
export const savedNow = (saved: string) => `Saved now: ${saved}. Next replaces it.`;

export interface Way { id: string; name: string; who: string; needs: string }
/** The ways to fly, in the words of who flies them, with what each needs and uses. */
export function waysOf(): Way[] {
  const all: [id: string, who: string, needs: string][] = [
    [SCENARIO.airlineOnline, 'For a virtual airline, on the network.', told("Needs your airline's site, your {planner} name and your {network} ID.")],
    [SCENARIO.airlineOffline, 'For a virtual airline, alone.', told("Needs your airline's site and your {planner} name.")],
    [SCENARIO.plannedOnline, 'On the network, without an airline.', told('Needs your {planner} name and your {network} ID.')],
    [SCENARIO.plannedOffline, 'Alone, with a real plan.', told('Needs your {planner} name.')],
    ['justFly', 'Nothing planned. wayPoint records the flight.', 'Needs nothing.'],
  ];
  return all.map(([id, who, needs]) => { const tools = toolNames(toolsOf(id)); return { id, name: scenarioName(id), who, needs: tools ? `${needs} Uses ${tools}.` : needs }; });
}
/** The ways in their own order, with one of them turned. */
export const turned = (ways: readonly string[], id: string, on: boolean): string[] => waysOf().map((w) => w.id).filter((one) => (one === id ? on : ways.includes(one)));
/** What becomes of the picks. */
export const waysSay = (ways: readonly string[]) => [
  `Fly opens with ${scenarioName(ways[0] ?? 'justFly')}.`,
  'When you press Dispatch, wayPoint books, plans and files in windows of its own, starts your apps and connects. You sign in there once. Any of it can be switched off in Flows.',
];

export const bookSays = () => ({
  label: 'Book for me',
  note: say("wayPoint reads your airport and flights and books when you press Dispatch. {airline}'s rules don't allow unauthorised automated access, and wayPoint has no approval from them yet, so your account could be affected."),
});

const isPin = (typed: string) => /^[0-9]{4,8}$/.test(typed);
/** What is wrong with a new PIN and its repeat, and at which of the two. */
export const pinWrong = (pin: string, repeat: string): { field: 0 | 1; text: string } | null => (!isPin(pin) ? { field: 0, text: 'Use 4 to 8 digits.' } : pin !== repeat ? { field: 1, text: 'The two PINs are different.' } : null);
