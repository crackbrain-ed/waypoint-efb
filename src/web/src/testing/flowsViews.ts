// The Flows page as the page is given it, by the views of the gallery's scene. Every plugin and every app is invented.
import type { AppRow, FlowLine, PluginCatalogue, SetupView, Snapshot } from '../state.ts';
import { invented } from './settingsViews.ts';
import { load, loadSetup } from './snapshots.ts';

export interface FlowsView { snapshot: Snapshot; view: SetupView; catalogue: PluginCatalogue; device: boolean; scenario: keyof NonNullable<SetupView['flows']>; step?: string; app?: string; /** What "Add an app" lists, where it is open. */ found?: { id: string; name: string }[] }

/** The roles of the settings' plugins, with a second app that comes with the sim. */
export function flowsCatalogue(): PluginCatalogue {
  const c = invented(), named = { site: 'Example Air', plans: 'Example Plans', live: 'ExNet', track: 'Example Tracker', wx: 'Example Weather', chat: 'Example Client' } as Record<string, string>;
  for (const p of c.plugins) {
    if (named[p.id]) p.name = named[p.id];
    Object.assign(p, { state: 'on', reason: null, isOff: undefined });
  }
  Object.assign(c.plugins.find((p) => p.id === 'chat')!, { ticked: true, settings: [{ key: 'disconnectAfter', kind: 'choice', label: 'Disconnect after parking', value: 'after30', canChange: true, save: { route: '/api/setup/chat/disconnect-after', field: 'value' },
    choices: [['atStand', 'At the stand'], ['after5', '5 min'], ['after10', '10 min'], ['after15', '15 min'], ['after30', '30 min'], ['never', 'Never']].map(([value, label]) => ({ value, label })) }] });
  return c;
}
const line = (id: string, does: string, more: Partial<FlowLine> = {}): FlowLine => ({ id, name: id, does, byWayPoint: true, state: 'found', control: { kind: 'switch', on: true, enabled: true }, group: null, place: null, ...more });
const service = (id: string, does: string, byWayPoint = true, more: Partial<FlowLine> = {}) => line(id, does, { byWayPoint, state: 'account', control: { kind: 'account', on: byWayPoint, enabled: true }, ...more });
const mine = (id: string, name: string, place: FlowLine['place'], more: Partial<FlowLine> = {}) => line(id, 'wayPoint starts it', { name, group: 'own', place, ...more });

const START = 'wayPoint starts it', apps = (): FlowLine[] => [
  line('wx', START, { place: 'before' }), mine('x-1', 'Example Moving Map', 'before'),
  line('msfs2024', 'wayPoint starts it and waits until it is ready', { place: 'sim' }), line('load', 'Starts with the sim; wayPoint follows boarding', { byWayPoint: false, control: null }),
];
const chat = line('chat', 'wayPoint starts it and connects it', { place: 'after' }), real = service('real', 'Finds the real flight on your route for the debrief. Without a key it uses a free source', true, { state: 'notSetUp' });
const report = (on: boolean) => line('report', on ? 'wayPoint submits it in Example Tracker' : 'You press Submit', { byWayPoint: on, control: { kind: 'switch', on, enabled: true } });
const flows = (): NonNullable<SetupView['flows']> => {
  const airline = (online: boolean) => [
    service('site', 'wayPoint books the flight'), service('plans', 'Example Air generates the plan. wayPoint reads it'), ...(online ? [service('live', 'wayPoint files the plan once every value matches')] : []),
    ...apps(), ...(online ? [chat] : []), line('track', 'wayPoint handles it', { place: 'after' }), report(false), real,
  ];
  const planned = (online: boolean) => [service('plans', 'wayPoint generates the plan'), ...(online ? [service('live', 'wayPoint files the plan once every value matches')] : []), ...apps(), ...(online ? [chat] : []), real];
  return JSON.parse(JSON.stringify({ vamsysVatsim: airline(true), vamsysOffline: airline(false), simbriefVatsim: planned(true), simbriefOffline: planned(false), justFly: [...apps(), real] }));
};
const app = (id: string, name: string, more: Partial<AppRow> = {}): AppRow => ({ id, name, tool: false, on: false, moment: 'beforeSim', close: false, state: 'notRunning', ...more });

export function flowsSetup(): SetupView {
  const v = loadSetup('apps'), tool = (id: string, name: string) => app(id, name, { tool: true });
  return {
    ...v, simbrief: 'saved', vatsim: 'saved', airline: 'saved', bookForMe: true, makePlan: true, fileForMe: true, simBriefInBrowser: false, featured: 'vamsysVatsim', featuredAt: '2026-12-20T19:00:00Z', suggestedOrder: true,
    vPilot: { ...v.vPilot, on: true, state: 'ready' }, pegasus: { ...v.pegasus, on: true, submit: false }, flows: flows(),
    tools: ['wx', 'msfs2024', 'load', 'chat', 'track'].map((id) => ({ id, found: true, ticked: true })) as SetupView['tools'],
    starting: { on: true, tools: ['wx', 'msfs2024', 'chat', 'track'].map((id) => ({ id, start: true })) }, closing: { on: true, tools: ['wx', 'load', 'chat'].map((id) => ({ id, close: true })) },
    apps: { scanned: true, canChange: true, simListReadable: true, groups: [
      { id: 'weather', title: 'Weather', apps: [tool('wx', 'Example Weather')] }, { id: 'online', title: 'Online', apps: [tool('chat', 'Example Client'), app('talk', 'Example Voice Chat')] },
      { id: 'airline', title: 'Airline', apps: [tool('track', 'Example Tracker')] }, { id: 'charts', title: 'Charts', apps: [app('charts', 'Example Charts')] },
      { id: 'aircraft', title: 'Aircraft', apps: [tool('load', 'Example Loader')] }, { id: 'own', title: 'Added by you', apps: [app('x-1', 'Example Moving Map', { on: true, close: true, options: '--full', project: '' })] },
    ] },
  } as SetupView;
}
/** The line with this id, in every flow. */
export const change = (view: SetupView, id: string, more: Partial<FlowLine>) => { for (const all of Object.values(view.flows!)) for (const l of all) if (l.id === id) Object.assign(l, more); };

/** What the core says once a plugin is off: its lines do nothing, and what is saved stays. */
export function plugOff(told: Pick<FlowsView, 'view' | 'catalogue'>, id: string) {
  const { view, catalogue } = told, plugin = catalogue.plugins.find((p) => p.id === id)!, role = catalogue.page!.about.find((a) => a.id === id)?.role;
  plugin.state = 'off';
  if (plugin.ticked !== undefined) {
    plugin.ticked = false;
    view.tools.find((t) => t.id === id)!.ticked = false;
    view.starting.tools = view.starting.tools.filter((t) => t.id !== id);
    if (id !== 'track') return change(view, id, { does: 'You start it', byWayPoint: false, control: { kind: 'switch', on: false, enabled: true } });
  } else plugin.isOff = true;
  const out: Partial<FlowLine> = { does: `${plugin.name} is off in Plugins`, byWayPoint: false, control: null, pluginOut: true,
    // The program itself is still on the PC.
    ...(id !== 'track' && { state: 'missing' }) };
  change(view, id, out);
  if (role === 'tracker') change(view, 'report', out);
  if (role === 'planner') change(view, 'chat', { does: 'wayPoint starts it; you press Connect' });
  if (role === 'planner') for (const [one, does] of [['live', 'You file your plan'], ['site', 'You book it'], ['track', 'You handle it'], ['report', 'You press Submit']]) change(view, one, { byWayPoint: false, does: `${does} while ${plugin.name} is off` });
}

const snapshot = (): Snapshot => ({ ...load('start-empty'), sessions: undefined });
/** No flight is there: only then is something said of versions. */
const ground = (): Snapshot => ({ ...snapshot(), flight: null });
const make = (more: Partial<FlowsView> = {}, then?: (v: FlowsView) => void): FlowsView => {
  const v: FlowsView = { snapshot: snapshot(), view: flowsSetup(), catalogue: flowsCatalogue(), device: false, scenario: 'vamsysVatsim', ...more };
  if (v.device) {
    v.view.apps!.canChange = false;
    for (const g of v.view.apps!.groups) for (const a of g.apps) { delete a.options; delete a.project; }
  }
  then?.(v);
  return v;
};
/** Not set up, not signed in, not found. */
function marked({ view, snapshot: s }: FlowsView) {
  view.simbrief = 'none';
  change(view, 'plans', { state: 'notSetUp', byWayPoint: false, does: 'You press Generate in the planner' });
  s.sessions = { live: 'signedOut' } as unknown as Snapshot['sessions'];
  change(view, 'chat', { state: 'missing', byWayPoint: false, control: null });
  change(view, 'x-1', { state: 'missing', control: null });
  view.apps!.groups.at(-1)!.apps[0].state = 'missing';
  view.starting.tools = view.starting.tools.filter((t) => t.id !== 'chat');
  view.vPilot.state = 'notFound';
  s.setup.fileForMe = true;
}
/** What the core says of the versions, by the app: `newer`, with both of them and the maker's page. */
export function versions(view: SetupView, said: Record<string, Partial<AppRow>>) {
  for (const { apps: all } of view.apps!.groups) for (const a of all) if (said[a.id]) Object.assign(a, said[a.id]);
}
export const newer = (version: string, newest: string, page?: string): Partial<AppRow> => ({ version, newest, verdict: 'newer', listed: true, page });
const some = (view: SetupView) => versions(view, { load: newer('4.1.3', '4.1.4'), chat: newer('3.12.1', '3.12.2', 'https://example.com/client'), charts: newer('1.20.0', '1.20.1', 'https://example.com/charts') });
/** An app the pilot switched on, which starts with wayPoint and has a newer version. */
function chartsOn({ view }: FlowsView) {
  versions(view, { charts: { ...newer('2.3.0', '2.4.0', 'https://example.com/charts'), on: true, moment: 'withWayPoint' } });
  for (const all of Object.values(view.flows!)) all.splice(all.findIndex((l) => l.id === 'wx'), 0, line('charts', 'wayPoint starts it', { name: 'Example Charts', group: 'charts' }));
}
/** An app the pilot added, with its project on GitHub, that starts with wayPoint. */
function follows(view: SetupView, said: Partial<AppRow>) {
  versions(view, { 'x-1': { moment: 'withWayPoint', close: false, options: '', ...said } });
  for (const all of Object.values(view.flows!)) {
    const [own] = all.splice(all.findIndex((l) => l.id === 'x-1'), 1);
    all.splice(all.findIndex((l) => l.id === 'wx'), 0, { ...own, place: null });
  }
}
export const flowsViews: Record<string, () => FlowsView> = {
  line: () => make(),
  booking: () => make({}, ({ view }) => { view.bookForMe = false; view.pegasus.submit = true; change(view, 'site', { byWayPoint: false, does: 'You book in Example Air' }); change(view, 'report', { byWayPoint: true }); }),
  apps: () => make({ step: 'start' }),
  app: () => make({ step: 'start', app: 'x-1' }, ({ view }) => { view.suggestedOrder = false; versions(view, { 'x-1': { state: 'running', administrator: true } }); }),
  add: () => make({ step: 'start', found: [{ id: 'inst-1', name: 'Example Radar' }, { id: 'inst-2', name: 'Example Extended Ground Service Tracker and Loader' }] }),
  report: () => make({ step: 'report' }),
  off: () => make({ step: 'start' }, (v) => { plugOff(v, 'track'); plugOff(v, 'chat'); plugOff(v, 'live'); }),
  connect: () => make({ step: 'connect' }),
  connectOff: () => make({ step: 'connect' }, ({ view }) => { view.vPilot.on = false; change(view, 'chat', { byWayPoint: false, does: 'wayPoint starts it; you press Connect' }); }),
  marks: () => make({ step: 'connect', scenario: 'simbriefVatsim' }, marked),
  free: () => make({ scenario: 'justFly' }),
  device: () => make({ device: true, step: 'start' }),
  version: () => make({ snapshot: ground(), step: 'start', app: 'chat' }, ({ view }) => some(view)),
  versionOn: () => make({ snapshot: ground(), step: 'start', app: 'charts' }, chartsOn),
  project: () => make({ snapshot: ground(), step: 'start', app: 'x-1' }, ({ view }) => follows(view, { ...newer('2.3.0', '2.4.0', 'https://github.com/example/moving-map/releases/latest'), project: 'example/moving-map' })),
  projectOdd: () => make({ snapshot: ground(), step: 'start', app: 'x-1' }, ({ view }) => follows(view, { version: '2.3.0', verdict: 'cantTell', unmatched: true, project: `example-organisation-with-a-long-name/${'moving-map-'.repeat(8)}for-the-sim` })),
  versionDevice: () => make({ snapshot: ground(), device: true, step: 'start' }, ({ view }) => { some(view); versions(view, { chat: { page: undefined }, charts: { page: undefined } }); }),
};
