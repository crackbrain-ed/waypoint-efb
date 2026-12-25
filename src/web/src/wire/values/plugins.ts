// Accounts and Plugins: who the pilot is, and what wayPoint may use.
import type { ValueRow } from '../rows.ts';

export const plugins = {
  'acct.rows': {
    shows: 'The accounts, each set up or not and signed in or not',
    reads: ['setup.airlineSite', 'setup.planner', 'setup.plannerName', 'setup.plannerProof', 'setup.plannerInBrowser', 'setup.network', 'setup.networkId', 'setup.traffic', 'setup.trafficUsage', 'setup.trafficLimit', 'setup.trafficLeft',
      'plugins.settings', 'plugins.keptKeys', 'live.sessions', 'live.listsAirline', 'live.listsAt'],
    shape: ['stage/accounts.ts'], missing: { says: 'Not set up; a secret is "set" or "not set"' }, pace: 'press',
  },
  'plg.rows': { shows: 'The plugins: name, what each gives, its state', reads: ['plugins.rows', 'plugins.states', 'plugins.reasons'], shape: ['stage/plugins.ts'], missing: { says: 'Failed, with its reason' }, pace: 'press' },
  // A program has its tick. Every other plugin says whether it is off, and holds the press where this page may make it.
  'plg.use': { shows: 'The switch of a row', reads: ['plugins.ticked', 'plugins.off', 'plugins.use'], shape: ['stage/plugins.ts'], missing: { says: 'no switch, and why' }, pace: 'press' },
  'plg.version': { shows: "The plugin's version, and the program's own", reads: ['plugins.versions', 'plugins.programVersions'], shape: ['stage/plugins.ts'], missing: 'hide', pace: 'open' },
  'plg.off': { shows: '"plugin off" at a step, a value or a list', reads: ['live.pluginsOn', 'live.pluginReasons', 'live.pluginTicks', 'live.pluginLines', 'plugins.whenOff'], shape: ['stage/plugins.ts'], missing: 'hide', pace: 'snap', until: 'F1' },
  'plg.need': { shows: 'The plugin this flight needs, which is off', reads: ['live.needs'], shape: ['stage/plugins.ts'], missing: 'hide', pace: 'snap', until: 'E9a' },
} as const satisfies Record<string, ValueRow>;
