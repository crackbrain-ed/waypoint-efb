// Plugins: what wayPoint may use. The groups, the rows and what is in them come from the catalogue, in its order; a switch shows what the
// core said last and nothing else.
import { CHECK_AGAIN } from '../phrases.ts';
import { doesIt } from '../pluginNotes.ts';
import type { Plugin, PluginCatalogue, PluginSetting, SetupView, Snapshot } from '../state.ts';
import { roleOf } from '../tools.ts';
import { live, plugins as read, setup } from '../wire/select.ts';
import { fields, hasAccount, missing } from './accounts.ts';
import { DISCONNECT_AFTER, NEEDS, NOT_READ, overRows, PC_ONLY, saidOnce, settingsUnread, type RowControl, type RowPress, type SettingRow, type Told } from './settings.ts';

/** Its work is a step of a flight, which the pilot does while it has failed. */
const asks = (id: string) => ['airline', 'planner', 'network', 'client', 'tracker'].includes(roleOf(id) ?? '');

export interface PluginGroup { id: string; title: string; note?: string; end?: RowPress; rows: SettingRow[] }

export const pluginKey = (plugin: string) => `plugin-${plugin}`;
/** The plugin whose link has a switch of its own in Look. */
const CHARTS = 'charts';
const KINDS = ['account', 'secret', 'signIn', 'switch', 'choice', 'number', 'info'];
/** So much of a version is drawn. */
const LONGEST = 24;
const cut = (text: string) => (text.length > LONGEST ? `${text.slice(0, LONGEST - 1)}…` : text);

const titles: Record<string, Pick<PluginGroup, 'title' | 'note'>> = {
  networks: { title: 'Networks', note: 'The online services wayPoint works with.' }, apps: { title: 'Apps on this PC' }, aircraft: { title: 'Aircraft' },
};

/** What the page reads the plugins again for: a sign-in, and a switch pressed elsewhere. The second changes the setup too. */
export const watched = (s: Snapshot) => ({ sessions: JSON.stringify(live.sessions(s)), switches: JSON.stringify([live.pluginsOn(s), live.pluginReasons(s), live.pluginTicks(s)]) });

const to = (press: 'plg.toAccount' | 'plg.toPlugins' | 'plg.toFlows', plugin: string, text: string, name: string): RowPress => ({ press, args: { plugin }, text, name });

/** What wayPoint does there, or what it goes with: words, and a way to where it is changed. Never a second switch. */
function info(p: Plugin, one: PluginSetting, told: Told): SettingRow {
  const { label, value, words, link } = one, key = `${pluginKey(p.id)}-${one.key}`;
  const says = typeof value === 'boolean' ? (doesIt(one, told.view) ? 'On' : 'Off') : value === undefined ? undefined : String(value);
  const other = link?.startsWith('plugins/') ? read.rows(told.catalogue).find((q) => q.id === link.slice('plugins/'.length)) : undefined;
  const lead = link === 'flows' ? to('plg.toFlows', p.id, 'See Flows', `${p.name}, ${label}: see Flows`) : other && to('plg.toPlugins', other.id, words ?? other.name, `${p.name}, ${label}: ${words ?? other.name}`);
  return { key, label, state: says, note: lead ? undefined : words, control: lead && { kind: 'button', ...lead } };
}

/** Another plugin it needs is off. It keeps its own tick. */
const waits = (p: Plugin) => p.state === 'off' && !!p.reason?.startsWith(NEEDS);

/** Where the state leads: to the account that is missing, or to the plugin this one needs. */
function leadOf(p: Plugin, told: Told): RowPress | null {
  const account = (text: string) => (hasAccount(p) ? to('plg.toAccount', p.id, text, `${text}: ${p.name}`) : null);
  // The same word as in Accounts. A key is added on the PC only, so elsewhere it is how things stand.
  if (p.state === 'notSetUp') return account(missing(p) !== 'key' ? 'Not set up' : told.place === 'pc' ? 'Add key' : 'No key');
  if (p.state === 'signInNeeded') return account('Sign-in needed');
  if (!waits(p)) return null;
  const names = p.reason!.slice(NEEDS.length).split(' or '), other = read.rows(told.catalogue).find((q) => names.includes(q.name));
  return other ? to('plg.toPlugins', other.id, p.reason!, `${p.name} ${p.reason}`) : null;
}

/** The whole list as it goes back with one app switched: every other app keeps its tick. */
export const tickedWith = (view: SetupView, app: string, on: boolean): string[] => {
  const all = setup.tools(view), others = all.filter((t) => t.ticked && t.id !== app).map((t) => t.id);
  return on ? [...all.filter((t) => t.ticked || t.id === app).map((t) => t.id), ...(all.some((t) => t.id === app) ? [] : [app])] : others;
};
/** Where the switch of a plugin is saved, as the catalogue says it now. */
export const useOf = (catalogue: PluginCatalogue, plugin: string) => read.rows(catalogue).find((p) => p.id === plugin)?.use;

/** The switch, where this page may press it. One that is ticked and gone from the PC can still be switched off. */
function switchOf(p: Plugin, told: Told): RowControl | undefined {
  const name = `Use ${p.name}`;
  if (p.ticked !== undefined) {
    if (p.state === 'notFound' && !p.ticked) return undefined;
    return { kind: 'switch', press: 'plg.use.app', args: { plugin: p.id }, name, on: p.ticked };
  }
  return p.use && told.place === 'pc' ? { kind: 'switch', press: 'plg.use.plugin', args: { plugin: p.id }, name, on: !p.isOff && (p.state !== 'off' || waits(p)) } : undefined;
}

function row(p: Plugin, told: Told): SettingRow {
  const key = pluginKey(p.id), base: SettingRow = { key, label: p.name, sign: p.group === 'apps' ? { app: p.id } : { icon: p.icon ?? 'box' }, note: p.benefit ?? undefined };
  if (told.stale) return { ...base, state: NOT_READ };
  const versions = { version: p.version && `plugin ${cut(p.version)}`, detail: p.programVersion && cut(p.programVersion) };
  // Nobody knows how it is switched, so no switch says anything.
  if (settingsUnread(told.s)) return { ...base, ...versions, state: 'Switch not read' };
  const lead = leadOf(p, told), control = switchOf(p, told), off = p.state === 'off' || (!!p.isOff && p.state !== 'notFound');
  const all = (p.settings ?? []).filter((one) => one.key !== DISCONNECT_AFTER), infos = all.filter((one) => one.kind === 'info'), inside = [...infos.map((one) => info(p, one, told)), ...(hasAccount(p) ? [] : fields({ ...p, settings: all.filter((one) => one.kind !== 'info') }, key, told))];
  const open = told.open.has(key), text = open ? 'Close' : 'Details';
  const state = lead ? undefined : p.state === 'notFound' ? 'Not found on this PC' : p.state === 'failed' ? 'Not working' : p.state === 'notUsed' ? 'Not used' : p.state === 'notSetUp' ? 'Not set up' : p.state === 'signInNeeded' ? 'Sign-in needed'
    // The switch says it. Without one its word does.
    : control ? undefined : p.state === 'on' ? 'On' : p.reason ?? 'Off';
  const whose = p.yours ? ['Yours', state && state[0].toLowerCase() + state.slice(1)].filter(Boolean).join(', ') : state;
  const why = p.state === 'failed' ? [p.reason, asks(p.id) ? 'Its values are not known; its step asks you.' : 'Its values are not known.'].filter(Boolean).join(' ') : p.state === 'notUsed' ? p.reason ?? undefined : undefined;
  // A switch that is not here is on the PC; a file that is not used and one without a description have none anywhere.
  const elsewhere = !control && told.place === 'device' && p.ticked === undefined && p.state !== 'notUsed' ? PC_ONLY : undefined;
  return {
    ...base, ...versions, state: whose, tone: p.state === 'failed' || p.state === 'notUsed' ? 'caution' : undefined, control,
    links: [...(lead ? [lead] : []), ...(inside.length ? [{ press: 'plg.details', args: { key }, text, name: `${text}: ${p.name}`, opens: open }] : [])],
    // What the pilot goes without, in place of what it gives. Where no switch stands the word is the state's.
    note: off && p.whenOff ? (state === undefined ? `Off. ${p.whenOff}` : p.whenOff) : base.note,
    more: [why, p.id === CHARTS ? '"Show the Charts button" is in Look.' : undefined].filter(Boolean).join(' ') || undefined, elsewhere,
    under: open && inside.length ? inside : undefined,
  };
}

/** The pilot's own profiles are files in one folder: under the aircraft, with the way there. */
const folder = (told: Told): SettingRow => ({
  key: 'own-profiles', label: 'Your own profiles are files in one folder', elsewhere: told.place === 'pc' ? undefined : PC_ONLY,
  control: told.place === 'pc' ? { kind: 'button', press: 'plg.folder', args: {}, text: 'Open the folder' } : undefined,
});

/** Kinds of a setting no page draws: a later core's. */
export const unknownKinds = (catalogue: PluginCatalogue): string[] => [...new Set(read.rows(catalogue).flatMap((p) => (p.settings ?? []).map((one) => one.kind as string)))].filter((kind) => !KINDS.includes(kind));

/** The groups in the order their first plugin stands in. */
export function pluginGroups(told: Told): PluginGroup[] {
  const groups = new Map<string, Plugin[]>();
  for (const p of read.rows(told.catalogue)) groups.set(p.group ?? '', [...groups.get(p.group ?? '') ?? [], p]);
  const drawn = [...groups].map(([id, all]) => ({
    id, ...(Object.hasOwn(titles, id) ? titles[id] : { title: 'Other plugins' }),
    rows: [...all.map((p) => row(p, told)), ...(id === 'aircraft' && !told.stale ? [folder(told)] : [])],
    end: id === 'apps' ? { press: 'plg.toFlows', args: {}, text: 'Start and order: Flows' } : id === 'aircraft' && !told.stale ? { press: 'plg.read', args: {}, text: CHECK_AGAIN, name: 'Check again: aircraft profiles' } : undefined,
  }));
  if (overPlugins(drawn).length) return drawn;
  // They are one group of the page: at most one row of them all says it.
  const all = saidOnce(drawn.flatMap(({ rows }) => rows));
  return drawn.map((group) => ({ ...group, rows: all.splice(0, group.rows.length) }));
}
/** The line over all of them, for a page where only the PC changes some. */
export const overPlugins = (groups: readonly PluginGroup[]): SettingRow[] => overRows(groups.flatMap(({ rows }) => rows));

