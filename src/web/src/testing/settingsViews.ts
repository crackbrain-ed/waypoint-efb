// The Settings page as the page is given it, by the views of the gallery's scene. Every plugin is invented: one of each state.
import type { Plugin, PluginCatalogue, PluginSetting, SetupView, Snapshot } from '../state.ts';
import type { PhoneTold } from '../stage/setPhone.ts';
import { backupNow, FIX, others, phoneOn, resetNow, type Others } from './settingsOthers.ts';
import { load, loadSetup } from './snapshots.ts';

const VERSION = '1.0.14', info = (key: string, label: string, more: Partial<PluginSetting>): PluginSetting => ({ key, kind: 'info', label, ...more });
const site = (value: string | undefined): PluginSetting => ({ key: 'site', kind: 'account', label: "Your airline's site address", ...(value ? { value } : {}), help: 'Copy it from the address bar. wayPoint opens it in a window of its own.', save: { route: '/api/setup/airline', field: 'value' }, canChange: true });

/** Every state a row can have: on, off, not found, not set up, sign-in needed, failed, waiting for another one; a long name and a long version. */
export function invented(onDevice = false): PluginCatalogue {
  const use = (id: string) => (onDevice ? {} : { use: { route: `/api/plugins/${id}/settings`, field: 'value', with: { key: 'use', version: 'v1' } } });
  const net = (id: string, name: string, icon: string, benefit: string, more: Partial<Plugin> = {}): Plugin => ({ id, name, group: 'networks', icon, benefit, state: 'on', reason: null, version: VERSION, ...use(id), ...more } as Plugin);
  const app = (id: string, name: string, benefit: string, more: Partial<Plugin> = {}): Plugin => ({ id, name, group: 'apps', icon: 'app', benefit, state: 'on', reason: null, version: VERSION, programVersion: '2.4.1', ticked: true, ...more } as Plugin);
  const plugins: Plugin[] = [
    net('site', 'Example Airlines', 'ticket', "Your airline's booking page.", { settings: [site('https://example-air.example'),
      { key: 'signIn', kind: 'signIn', label: 'Sign-in', session: 'signedIn', save: { route: '/api/sessions/vamsys/sign-in' }, canChange: true },
      info('bookForMe', 'Book for me', { value: true, link: 'flows' }), info('tracker', 'Tracker', { words: 'Example Tracker', link: 'plugins/track' })] }),
    net('plans', 'Example Plans', 'route', 'The plan and its waypoints.', { state: 'signInNeeded', settings: [
      { key: 'identity', kind: 'account', label: 'Pilot name', value: 'example-pilot', help: 'The name on your account page.', save: { route: '/api/setup/simbrief', field: 'value', with: { from: 'connections' } }, canChange: true },
      { key: 'signIn', kind: 'signIn', label: 'Sign-in', session: 'signedOut', canChange: false },
      { key: 'browser', kind: 'switch', label: 'Use my browser instead', value: false, help: 'For a sign-in with another account. The plan opens in your browser, and you press Generate there.', save: { route: '/api/setup/simbrief/browser', field: 'on' }, canChange: true }] }),
    net('live', 'Example Network', 'globe', 'Who is online, and the flight plan check.', { state: 'off', isOff: true, whenOff: 'Flights are not looked for there. You file and check the plan yourself.', settings: [
      { key: 'id', kind: 'account', label: 'Member number', value: '9000001', help: 'wayPoint reads public data for this number.', save: { route: '/api/setup/vatsim', field: 'value' }, canChange: true },
      { key: 'signIn', kind: 'signIn', label: 'Sign-in', session: 'signedOut', save: { route: '/api/sessions/vatsim/sign-in' }, canChange: true }] }),
    net('real', 'Example Flights', 'plane', 'The real flight on your route.', { state: 'notSetUp', settings: [
      { key: 'key', kind: 'secret', label: 'Key', value: 'not set', help: 'Without a key a free source is used. The key stays on this PC.', save: { route: '/api/setup/fr24', field: 'token' }, canChange: !onDevice },
      { key: 'ceiling', kind: 'number', label: 'Monthly limit', value: 2000, min: 0, max: 100000, save: { route: '/api/setup/fr24-ceiling', field: 'ceiling' }, canChange: true }] }),
    net('sky', 'Example Forecast', 'cloud', 'The forecast and the SIGMETs.', { state: 'failed', reason: 'It stopped answering.' }),
    app('load', 'Example Loader', 'Boarding and fuel.'),
    app('track', 'Example Tracker', 'Follows your flight for your airline.', { state: 'off', reason: 'needs Example Network' }),
    app('wx', 'Example Weather for the whole of the simulated world', 'Weather of the hour.', { version: '1.0.14-beta.3+build.2026.12.25', programVersion: '12.0.4711.20261225-preview', settings: [info('startClose', 'Started and closed by wayPoint', { words: 'see Flows', link: 'flows' })] }),
    app('chat', 'Example Client', 'Connects you to the network.', { state: 'notFound', ticked: false, programVersion: undefined }),
    { id: 'xtwn', name: 'Example XTWN', group: 'aircraft', icon: 'plane', benefit: 'Types: XTWN', state: 'on', reason: null, version: VERSION, ...use('xtwn'), settings: [info('reads', 'Reads', { words: 'flap names.' })] } as Plugin,
    { id: 'own-xjet', name: 'Example XJET', group: 'aircraft', icon: 'plane', benefit: 'Types: XJET', state: 'off', isOff: true, reason: null, yours: true, ...use('own-xjet') } as Plugin,
    { id: 'yours.2', name: 'broken.json', group: 'aircraft', icon: 'plane', benefit: null, state: 'notUsed', reason: "It has a field wayPoint doesn't know.", yours: true } as Plugin,
  ];
  const help = { steps: ['Sign in there in your browser and open your account page.', 'Copy the number shown at the top.'], cant: "Can't find it? It is also in the first email you got.", link: 'https://plans.example/account', words: 'plans.example/account', hosts: ['plans.example'] };
  const about = [['site', 'airline'], ['plans', 'planner'], ['live', 'network'], ['real', 'realFlights'], ['load', 'loading'], ['track', 'tracker'], ['wx', 'weather'], ['chat', 'client']].map(([id, role]) => ({ id, role, ...(id === 'plans' ? { help } : {}) }));
  return { plugins, page: { about, tiles: [], scenarios: [], asks: {} } } as unknown as PluginCatalogue;
}

/** A key of each kind: one the pilot saved, one whose plugin is out, one still to come; a sign-in that is a press. */
function withKeys(onDevice = false): PluginCatalogue {
  const c = invented(onDevice), of = (id: string) => c.plugins.find((p) => p.id === id)!;
  Object.assign(of('real'), { state: 'on' });
  Object.assign(of('real').settings![0], { value: 'set', ending: '1234', remove: { route: '/api/setup/fr24/remove' } });
  Object.assign(of('live'), { state: 'signInNeeded', isOff: undefined });
  c.page!.kept = [{ id: 'gone', name: 'Example Routes', label: 'Key for the route search', remove: { route: '/api/plugins/gone/settings', with: { key: 'key' } }, canChange: !onDevice }];
  return c;
}

export interface SettingsView { snapshot: Snapshot; view: SetupView; catalogue: PluginCatalogue; device: boolean; /** The rows that are opened, by their key and the press. */ opens: [key: string, press: string, text?: string][]; /** The section that is shown by its name, or the word in it that is scrolled to. Without it the page is as it opens. */ to?: string; others: Others; /** The PIN fields that are open. */ area?: PhoneTold['area'] }
const view = (): SetupView => ({ ...loadSetup('vamsys-done'), proof: null });
const snapshot = (): Snapshot => ({ ...load('start-empty'), sessions: undefined });
const make = (more: Partial<SettingsView> = {}): SettingsView => ({ snapshot: snapshot(), view: view(), catalogue: invented(more.device), device: false, opens: [], to: 'Accounts', others: others(), ...more });
const withPin = (more: Partial<Others> = {}) => others({ pin: { pinSet: true, lockAfterMinutes: 15 }, phone: phoneOn(), ...more });
const updating = (): Snapshot => ({ ...snapshot(), flight: null, update: { state: 'newer', version: '1.2.0', build: 1, newBuild: false, inApp: true, prompt: true, failed: false, checkedAt: '2026-01-02T10:00:00Z', couldNotCheck: false } });
/** The section that has this word; none where the page is as it opens. */
export const sectionOf = (to: string | undefined) => (to === undefined ? undefined : ({ Networks: 'Plugins', 'Apps on this PC': 'Plugins', Aircraft: 'Plugins', 'In flight': 'Notifications' } as Record<string, string>)[to] ?? to);
export const settingsViews: Record<string, () => SettingsView> = {
  accounts: () => make(),
  open: () => make({ opens: [['account-plans', 'acct.open'], ['account-plans-where', 'acct.where'], ['account-real', 'acct.open']] }),
  keys: () => make({ catalogue: withKeys(), opens: [['account-live', 'acct.open'], ['account-real', 'acct.open']] }),
  keysOnDevice: () => make({ catalogue: withKeys(true), device: true, opens: [['account-real', 'acct.open']] }),
  kept: () => make({ catalogue: withKeys() }),
  plugins: () => make({ to: 'Networks' }),
  apps: () => make({ to: 'Apps on this PC', opens: [['plugin-wx', 'plg.details']] }),
  aircraft: () => make({ to: 'Aircraft' }),
  device: () => make({ device: true, to: 'Plugins' }),
  top: () => make({ to: undefined }),
  notify: () => make({ to: 'Notifications', others: others({ notify: { state: 'ready' } }) }),
  notifyOnDevice: () => make({ device: true, to: 'Notifications' }),
  samples: () => make({ to: 'In flight', opens: [['notify-samples', 'set.notify.samples']] }),
  phoneOff: () => make({ to: 'Phone and tablet', opens: [['phone-on', 'set.pin.open']], area: 'phone' }),
  phone: () => make({ to: 'Phone and tablet', others: withPin({ phone: phoneOn({ addresses: [{ address: '192.168.0.20', name: 'Wi-Fi', preferred: true }, { address: '192.168.0.21', name: 'Ethernet', preferred: false }], firewall: 'likely-blocked', fix: FIX }) }) }),
  pin: () => make({ to: 'Phone and tablet', others: withPin({ phone: phoneOn({ url: null, address: null }) }), opens: [['pin', 'set.pin.open', 'Change']], area: 'change' }),
  logbook: () => make({ to: 'Logbook', others: others({ tablet: { state: 'failed', wanted: true, unsure: false, reason: 'Access is denied.' }, backup: backupNow({ upgrade: true, notice: { state: 'failed', why: 'noRoom', flight: 'XAMPLE1' } }) }) }),
  waypoint: () => make({ to: 'wayPoint', snapshot: updating(), view: { ...view(), appVersions: { on: true, made: '2026-01-01' } } }),
  waypointProjects: () => make({ to: 'wayPoint', snapshot: updating(), view: { ...view(), appVersions: { on: true, made: '2026-01-01', projects: true } } }),
  topOnDevice: () => make({ device: true, to: undefined }),
  phoneOnDevice: () => make({ device: true, to: 'Phone and tablet', others: withPin() }),
  waypointOnDevice: () => make({ device: true, to: 'wayPoint', snapshot: updating(), view: { ...view(), appVersions: { on: false, made: '2026-01-01' } } }),
  waypointInFlight: () => make({ to: 'wayPoint', view: { ...view(), appVersions: { on: true, made: '2025-12-14', tooOld: true } }, snapshot: { ...updating(), flight: { ...snapshot().flight!, active: true } }, others: others({ reset: resetNow(false) }) }),
};
