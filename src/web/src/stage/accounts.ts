// Accounts: who the pilot is at each service. One row for each plugin that has an account, a key or a sign-in, with what is saved there.
// Its fields open under it. All of it is drawn from the catalogue, and each field is saved where the catalogue says.
import { findHelp, findLink } from '../findHelp.ts';
import { airlineName, airlineSays } from '../flyModel.ts';
import { KEY, SITE, UNTIL_TOLD } from '../oldNames.ts';
import { CHECK_AGAIN } from '../phrases.ts';
import { noteOf, siteOf, stepOf } from '../pluginNotes.ts';
import { proofLine, siteHost } from '../setup.ts';
import type { Plugin, PluginSetting, SessionState, Snapshot } from '../state.ts';
import { roleOf } from '../tools.ts';
import { formatNumber } from '../wire/format.ts';
import { say } from '../wire/names.ts';
import { live, plugins as read, setup } from '../wire/select.ts';
import { isRoute, NOT_READ, PC_ONLY, saidOnce, settingsUnread, type Checked, type SettingRow, type Told } from './settings.ts';

export const accountKey = (plugin: string) => `account-${plugin}`;
const HOLDS = ['account', 'secret', 'signIn'];
/** It has a place in Accounts. */
export const hasAccount = (p: Plugin): boolean => !p.yours && !!p.settings?.some((one) => HOLDS.includes(one.kind));

/** The row its key is typed in. */
export const secretKey = (p: Plugin | undefined): string | undefined => { const one = p?.settings?.find((s) => s.kind === 'secret'); return one && `${accountKey(p!.id)}-${one.key}`; };

const signed: Record<SessionState, string> = { checking: 'Checking the sign-in', signedIn: 'Signed in', signedOut: 'Not signed in', cantTell: 'Sign-in not checked' };
const small = (text: string) => text[0].toLowerCase() + text.slice(1);
const lacks = (one: PluginSetting) => (one.kind === 'account' && !one.value) || (one.kind === 'secret' && one.value !== 'set');
/** What is missing, in a word. */
export const missing = (p: Plugin): 'key' | 'account' | null => { const one = p.settings?.find(lacks); return one ? (one.kind === 'secret' ? 'key' : 'account') : null; };

/** The live session is ahead of the catalogue, which is read again after it. Without a connection nobody knows whether a look still runs. */
function sessionOf(one: PluginSetting, { s, lost }: Told): SessionState | undefined {
  const site = siteOf(one.save), seen = (site && live.sessions(s)?.[site]) || one.session;
  return lost && seen === 'checking' ? 'cantTell' : seen;
}

const credits = (n: number | null | undefined) => (typeof n === 'number' ? formatNumber(n) : 'not known');

/** The check before it is sent. The network's says its name, which the check of today has written into it. */
function check(one: PluginSetting) {
  return (typed: string): Checked => {
    const text = typed.trim(), bad = text ? noteOf(one).bad?.(text) : one.label;
    if (!text) return { says: 'Nothing is typed.' };
    if (bad) return { says: stepOf(one.save) === SITE.network ? say('Digits only: the number you sign in to {network} with.') : bad };
    return { value: one.kind === 'number' ? Number(text) : one.kind === 'secret' ? typed : text };
  };
}

function steps(p: Plugin, key: string, told: Told): SettingRow[] {
  const help = findHelp(p.id);
  if (!help) return [];
  const at = `${key}-where`, link = findLink(help);
  return [{
    key: at, label: '', steps: {
      press: { press: 'acct.where', args: { key: at }, text: 'Where do I find it?', name: `Where do I find it? ${p.name}`, opens: told.open.has(at) },
      list: help.steps, cant: help.cant, link: link && { ...link, page: [`help-${p.id}`] },
    },
  }];
}

/** The airline that was chosen in the box. */
export const airlineOf = (s: Snapshot, id: unknown) => live.listsAirline(s)?.list?.find((one) => one.id === id);

/** The pilot's airlines, under the field of its site: a choice where the account has several, else its name. */
function airlines(key: string, { s }: Told): SettingRow[] {
  const identity = live.listsAirline(s);
  if (!identity) return [];
  const says = airlineSays(identity), words = says.words && say(says.words.replaceAll(UNTIL_TOLD.airline, '{airline}').replace(/\.?$/, '.')), at = `${key}-airline`;
  return [
    says.list ? {
      key: at, label: 'Airline', wide: true, note: say('Switching changes the airline in every {airline} window you have open.'), more: words ?? undefined, still: says.working || live.listsAt(s) === 'reading',
      control: { kind: 'box', press: 'fly.airline.switch', args: {}, value: says.list.find((c) => c.current)?.id ?? null, hint: 'Not known which', options: says.list.map((c) => ({ id: c.id, text: `${c.name}, ${c.prefix}` })), close: 'Close', none: 'None fits' },
    } : { key: at, label: 'Airline', state: airlineName(identity), note: words ?? undefined },
    ...(says.window ? [{ key: `${at}-window`, label: 'You choose it in the window', control: { kind: 'button', press: 'fly.airline.choose', args: {}, text: 'Open the window' } } satisfies SettingRow] : []),
  ];
}

/** One setting of a plugin as rows. A kind nobody knows here draws nothing. */
function field(p: Plugin, one: PluginSetting, key: string, told: Told): SettingRow[] {
  const at = `${key}-${one.key}`, step = stepOf(one.save), label = one.label, onPc = told.place === 'pc', failed = p.state === 'failed';
  const may = !!one.canChange && isRoute(one.save), args = { save: one.save, setting: at };
  const elsewhere = one.canChange === undefined ? undefined : PC_ONLY;
  const typing = (press: string, type: 'text' | 'number' | 'secret', hint?: string) => ({
    kind: 'field', press, args, type, value: type === 'secret' ? '' : String(one.value ?? ''), hint, text: 'Save', name: `Save: ${label}`, check: check(one),
  } as const);
  switch (one.kind) {
    case 'account': {
      // What a plugin that failed said before is not today's: the help stands in its place.
      const proof = step === SITE.planner && !failed ? proofLine(told.view)?.text : undefined;
      return [
        may ? { key: at, label, wide: true, note: proof ?? one.help, control: typing('acct.save', 'text', step === SITE.network ? label : noteOf(one).placeholder) }
          : { key: at, label, state: one.value ? String(one.value) : 'Not set up', elsewhere },
        ...(may ? steps(p, key, told) : []),
        ...(one.value && roleOf(p.id) === 'airline' ? airlines(key, told) : []),
      ];
    }
    case 'secret': {
      const has = one.value === 'set', saved = one.ending ? `Saved, ends in ${one.ending}` : 'Saved', refused = has && told.refused === p.id && step === KEY.save;
      if (!may || !onPc) return [{ key: at, label, state: has ? saved : 'No key', elsewhere: PC_ONLY }];
      return [
        ...(has && isRoute(one.remove) ? [{ key: `${at}-saved`, label: saved, control: { kind: 'button', press: 'acct.key.remove', args: { remove: one.remove, name: p.name }, text: 'Remove', name: `Remove: ${label}` } } satisfies SettingRow] : []),
        {
          key: at, label, wide: true, control: typing('acct.key.save', 'secret'),
          note: refused ? say('{realFlights} did not accept the saved key. A new one is checked with {realFlights} before it replaces it. The key stays on this PC.') : one.help,
        },
        ...steps(p, key, told),
      ];
    }
    case 'number': {
      const has = step === KEY.ceiling && setup.traffic(told.view), used = setup.trafficUsage(told.view);
      const left = has ? `Credits left this month: ${credits(setup.trafficLeft(told.view))} of your ${credits(setup.trafficLimit(told.view))}.` : one.help;
      return [
        may ? { key: at, label, wide: true, note: left, control: typing('acct.key.limit', 'number') } : { key: at, label, state: one.value === undefined ? undefined : String(one.value), note: left, elsewhere },
        ...(has ? [{
          key: `${key}-usage`, label: typeof used === 'number' ? say(`{realFlights} counts ${credits(used)} credits used in the last 30 days`) : say('Credits used in the last 30 days: not read from {realFlights}'),
          control: { kind: 'button', press: 'acct.key.usage', args: {}, text: CHECK_AGAIN, name: 'Check again: credits used' },
        } satisfies SettingRow] : []),
      ];
    }
    case 'signIn': {
      const now = sessionOf(one, told);
      if (failed) return [{ key: at, label, note: 'Not known while the plugin is not working.' }];
      // Nothing is looked for there: nothing is said.
      if (!now) return [];
      const text = now === 'signedOut' ? 'Sign in' : now === 'cantTell' ? 'Check sign-in' : null;
      return [{
        key: at, label, state: signed[now], tone: now === 'signedOut' ? 'caution' : undefined, elsewhere: text && one.save && !may ? PC_ONLY : undefined,
        control: text && may ? { kind: 'button', press: 'acct.sign', args, text, name: now === 'signedOut' ? `Sign in to ${p.name}` : `Check sign-in to ${p.name}`, quiet: true } : undefined,
      }];
    }
    case 'switch': return [may ? { key: at, label, note: one.help, control: { kind: 'switch', press: 'acct.browser', args, name: label, on: one.value === true } }
      : { key: at, label, state: one.value === true ? 'On' : 'Off', elsewhere }];
    case 'choice': return [may ? { key: at, label, wide: true, note: one.help, control: { kind: 'box', press: 'acct.save', args, value: typeof one.value === 'string' ? one.value : null, hint: 'Choose', options: (one.choices ?? []).map((c) => ({ id: c.value, text: c.label })), close: 'Close', none: 'None fits' } }
      : { key: at, label, state: one.choices?.find((c) => c.value === one.value)?.label, elsewhere }];
    default: return [];
  }
}

/** What can be set of a plugin. Until its account is there, only the field for it. */
export function fields(p: Plugin, key: string, told: Told): SettingRow[] {
  const all = p.settings ?? [], empty = all.filter((one) => one.kind === 'account' && !one.value);
  return (empty.length ? empty : all).flatMap((one) => field(p, one, key, told));
}

/** What is saved and whether the pilot is signed in: "Example Air, signed in". */
function saved(p: Plugin, told: Told): string {
  const off = p.isOff ? 'Plugin is off. ' : '', why = missing(p);
  if (why) return `${off}${why === 'key' ? 'No key' : 'Not set up'}. ${p.benefit ?? ''}`.trim();
  const parts = (p.settings ?? []).flatMap((one) => {
    if (one.kind === 'secret') return [one.ending ? `Key ends in ${one.ending}` : 'Key saved'];
    if (one.kind === 'account') return [(roleOf(p.id) === 'airline' && live.listsAirline(told.s)?.name) || siteHost(String(one.value)) || String(one.value)];
    const now = one.kind === 'signIn' && p.state !== 'failed' && !p.isOff ? sessionOf(one, told) : undefined;
    return now ? [small(signed[now])] : [];
  });
  return `${off}${parts.join(', ')}`;
}

function account(p: Plugin, told: Told): SettingRow {
  const key = accountKey(p.id), base = { key, label: p.name, sign: { icon: p.icon ?? 'box' } };
  if (told.stale) return { ...base, state: NOT_READ };
  if (settingsUnread(told.s)) return { ...base, state: 'Account not read' };
  const open = told.open.has(key), under = fields(p, key, told), why = missing(p);
  const may = p.settings?.some((one) => one.canChange && (one.kind !== 'secret' || told.place === 'pc')), first = why && p.settings!.find(lacks)!.canChange && (why !== 'key' || told.place === 'pc');
  const text = open ? 'Close' : first ? (why === 'key' ? 'Add key' : 'Add') : may ? 'Change' : 'Details';
  return {
    ...base, state: p.state === 'failed' ? 'Not working' : undefined, tone: p.state === 'failed' ? 'caution' : undefined, note: saved(p, told), more: (p.state === 'failed' && p.reason) || undefined,
    control: under.length ? { kind: 'button', press: 'acct.open', args: { key, plugin: p.id }, text, name: `${text}: ${p.name} account`, opens: open } : undefined, under: open ? under : undefined,
  };
}

/** The accounts in the order of the catalogue, and under them the keys that are saved while their plugin can't be used, each with its one press. */
export function accountRows(told: Told): SettingRow[] {
  const catalogue = read.rows(told.catalogue).filter(hasAccount), kept = told.stale ? [] : read.keptKeys(told.catalogue) ?? [];
  const rows = (open: Told['open']): SettingRow[] => [
    ...catalogue.map((p) => account(p, { ...told, open })),
    ...kept.map((one): SettingRow => {
      const may = one.canChange && told.place === 'pc' && isRoute(one.remove);
      return {
        key: `kept-${one.id}`, sign: { icon: 'lock' }, label: `${one.name}: ${one.label}`, note: "Saved, but its plugin is not working. Look in Settings, Plugins.", elsewhere: may ? undefined : PC_ONLY,
        control: may ? { kind: 'button', press: 'acct.key.remove', args: { remove: one.remove, name: one.name }, text: 'Remove', name: `Remove: ${one.name}, ${one.label}` } : undefined,
      };
    }),
  ];
  return saidOnce(rows(told.open), rows(new Set(catalogue.map((p) => accountKey(p.id)))));
}

/** The plugin's row opens with what costs nothing and saves nothing: the source's own count of what was used. */
export const asksUsage = (p: Plugin | undefined): boolean => !!p?.settings?.some((one) => noteOf(one).look && one.value === 'set');
