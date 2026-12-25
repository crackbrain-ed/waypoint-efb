// The presses of Accounts and Plugins. What a plugin has saved goes where its catalogue says, with the field and the extra values it
// names: no route of a setting is known here. Each sends the version of the setup the page showed, and the core refuses an older one.
import { getPlugins, getSetup, ownFolder, post, postPlugin, postSetup, type HistoryChoice } from '../../answer.ts';
import { KEY, SITE } from '../../oldNames.ts';
import type { PcPage } from '../../onThePc.ts';
import type { PluginRoute, SetupView, Snapshot } from '../../state.ts';
import { asking, learn } from '../../tools.ts';
import type { PressRow } from '../rows.ts';

interface Shown { version: string }
/** A field of a plugin: where it is saved, and what was typed or chosen. */
interface Saved extends Shown { save: PluginRoute; value: string | number | boolean }
interface Removed extends Shown { remove: PluginRoute }
/** The one that is asked again tells the newer answer from the older one. */
interface Turn { turn: number }

const write = ({ route, field, with: more }: PluginRoute, version: string, value?: Saved['value'], rest = {}) =>
  post<SetupView>(route, { version, ...more, ...(field && value !== undefined ? { [field]: value } : {}), ...rest });
const save = ({ save: to, version, value }: Saved) => write(to, version, value);

const ofSetup = { who: 'all', with: 'setup' } as const;
const ofPc = { who: 'pc', with: 'setup' } as const;

export const plugins = {
  'set.read': { on: '"Read again" where the settings could not be read', does: 'read the setup', who: 'all', newest: true, each: ({ turn }: Turn) => String(turn), send: (_: Turn) => getSetup() },

  'acct.open': { on: '"Change", "Add", "Add key" and "Close" at an account', does: 'open its fields under the row, or close them', who: 'all' },
  'acct.where': { on: '"Where do I find it?"', does: 'open or close the steps', who: 'all' },
  'acct.find': { on: "The link under the steps", does: "open the service's own page outside wayPoint", who: 'all', opens: 'yes', leads: ({ page }: { page: PcPage }) => page },
  'acct.save': { ...ofSetup, on: "Field with Save: the planner's name, the network's ID, the airline's site", does: 'save it', kind: 'field', send: save },
  'acct.browser': { ...ofSetup, on: "Switch at the planner's account", does: "the planner's page in the pilot's own browser", kind: 'switch', send: save },
  // The core has no sign-out. A site is signed in to by the sessions' own press, open to a device as on the first screen.
  'acct.sign': { on: '"Sign in" at an account', does: "show the site's sign-in", who: 'all', opens: 'yes', snapshot: true, send: ({ save: { route } }: { save: PluginRoute }) => post<Snapshot>(route) },
  'acct.key.save': { ...ofPc, on: 'Field with Save: the key of the real flights', does: 'save the key; it never comes back', kind: 'field', send: save },
  'acct.key.remove': { ...ofPc, on: '"Remove" at a key, and its answer in the dialog', does: 'take the key away', send: ({ remove, version }: Removed) => write(remove, version) },
  'acct.key.keep': { on: '"Keep it" in the dialog', does: 'close the dialog', who: 'all' },
  'acct.key.usage': { ...ofSetup, on: '"Read again" at the usage; opening the account', does: 'read what was used', send: ({ version }: Shown) => postSetup(version, KEY.usage) },
  'acct.key.limit': { ...ofSetup, on: 'Field of the monthly limit', does: 'save the limit', kind: 'field', send: save },
  'acct.skip.planner': { ...ofSetup, on: "Link \"Skip\" at the planner's name", does: 'leave it out', send: ({ version }: Shown) => postSetup(version, `${SITE.planner}/skip`), until: 'F4' },
  'acct.skip.network': { ...ofSetup, on: "Link \"Skip\" at the network's ID", does: 'leave it out', send: ({ version }: Shown) => postSetup(version, `${SITE.network}/skip`), until: 'F4' },
  'acct.skip.airline': { ...ofSetup, on: "Link \"Skip\" at the airline's site", does: 'leave it out', send: ({ version }: Shown) => postSetup(version, 'airline/skip'), until: 'F4' },

  'plg.read': {
    on: 'Opening Settings; "Read again"', does: 'read the plugins', who: 'all', newest: true, each: ({ turn }: Turn) => String(turn),
    send: async (_: Turn) => {
      const mine = asking(), now = await getPlugins();
      learn(now, mine);
      return now;
    },
  },
  // The route takes the whole list: every other app goes back as it is.
  'plg.use.app': { ...ofSetup, on: "Switch of an app's row", does: 'wayPoint may use the apps that are ticked', kind: 'switch', send: ({ version, ticked }: Shown & { ticked: string[] }) => postSetup(version, 'tools', { ticked }) },
  // Route and body are the row's own, as the core gave them, for every plugin but an app. The version is in them.
  'plg.use.plugin': { ...ofPc, on: "Switch of a plugin's row", does: 'wayPoint may use it, or not', kind: 'switch', send: ({ use: { route, with: more, field }, on }: { use: PluginRoute; on: boolean }) => postPlugin(route, { ...more, [field ?? 'value']: on }) },
  'plg.details': { on: '"Details" and "Close" at a plugin', does: 'open what it does and goes with under the row, or close it', who: 'all' },
  // Not in the map: the press beside the pilot's own aircraft profiles, a plugin's setting that opens a window.
  'plg.folder': { on: '"Open the folder" of the aircraft profiles', does: "show the folder in Windows", who: 'pc', opens: 'yes', send: () => postPlugin(ownFolder, { key: 'open' }) },
  'plg.toAccount': { on: 'The state of a row that is not set up', does: 'open Accounts at that row', who: 'all' },
  'plg.toPlugins': { on: '"plugin off" anywhere; "needs" and the name of another plugin', does: 'open Plugins at that row', who: 'all' },
  'plg.toFlows': { on: '"Start and order: Flows"; "See Flows" under a plugin', does: "open Flows at the plugin's line", who: 'all' },

  // The answer rides on the ID's own request, from a device too.
  'hist.question.change': {
    ...ofSetup, on: 'Dialog "You have imported" history: Keep it, Remove it', does: 'answer with the change of the ID',
    send: ({ save: to, version, value, history }: Saved & { history: HistoryChoice }) => write(to, version, value, { history }),
  },
  'hist.question.leave': { on: 'The same dialog: Don\'t change the ID', does: 'close it; nothing is changed', who: 'all' },
  'hist.question.skip': { ...ofSetup, on: 'The same dialog, with the ID left out', does: 'answer with the ID taken away', send: ({ version, history }: Shown & { history: HistoryChoice }) => postSetup(version, `${SITE.network}/skip`, { history }), until: 'F4' },
  // Until the last group of Settings is built.
  'set.today': { on: '"The other settings, as today"', does: "open today's Settings in the new frame", who: 'all' },
  'set.back': { on: '"Back to the new Settings" over today\'s page', does: 'open the new rows again, and read both anew', who: 'all' },
} as const satisfies Record<string, PressRow>;
