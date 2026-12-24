// The other pages: Flows, Settings with Accounts and Plugins, and the first start.
import type { ValueRow } from '../rows.ts';

const NO_PICTURE = { says: 'the row is hidden without a picture' } as const;

export const pages = {
  'flows.count': { shows: 'How many of the steps wayPoint does', reads: ['setup.flows'], shape: ['stage/flows.ts'], missing: 'never', pace: 'press', until: 'F1' },
  'flows.yours': { shows: 'What is left to the pilot', reads: ['live.makesPlan', 'live.books', 'live.files', 'live.connects', 'live.handlesTracker', 'live.startsTools'], shape: ['stage/flows.ts'], missing: { says: 'You only press Dispatch.' }, pace: 'press', until: 'F1' },
  'flows.step': { shows: 'A step: icon, name, app, switch', reads: ['setup.flows', 'plugins.rows'], shape: ['tools.toolOf'], missing: { says: 'a plain tile' }, pace: 'press', until: 'F1' },
  'flows.options': { shows: "A step's options", reads: ['setup.apps', 'setup.starting', 'setup.closing', 'setup.tracker', 'setup.client'], shape: ['AppControls.AppControls'], missing: 'never', pace: 'press', until: 'F1' },
  'flows.apps': { shows: 'The found apps: switch and order', reads: ['setup.apps', 'setup.detected'], shape: ['YourApps.YourApps'], missing: { says: 'Not found, with its mark' }, pace: 'press', until: 'F1' },

  'set.rows': {
    shows: 'Every setting', reads: ['setup.window', 'setup.notifications', 'pin.set', 'pin.lockAfter', 'phone.on', 'phone.address', 'reset.allowed', 'reset.reason', 'backup.on', 'backup.last', 'live.update'],
    shape: ['Settings.Settings'], missing: { says: 'a masked value stays masked' }, pace: 'press', until: 'F3',
  },
  'set.theme': { shows: 'Theme', reads: [], page: 'the kept choice', shape: ['wire/keep.ts'], missing: { says: 'As Windows; Dark where the browser cannot say' }, pace: 'press', until: 'F6' },
  'set.name': { shows: 'What wayPoint calls the pilot', reads: [], shape: ['text'], missing: { says: 'nothing; the row is not shown on a device' }, pace: 'press', newInCore: [{ source: 'SetupView.callMe', task: 'C6' }], until: 'F6' },
  'set.bg.picture': { shows: 'Behind the page: the sky, the pictures, own pictures', reads: ['setup.picture', 'setup.ownPictures'], shape: ['stage/behind.ts'], missing: { says: 'the sky is chosen' }, pace: 'press', until: 'F6' },
  'set.bg.show': { shows: 'How much of the picture shows through', reads: ['setup.strength'], shape: ['stage/behind.ts'], missing: NO_PICTURE, pace: 'press', until: 'F6' },
  'set.bg.limit': { shows: "The slider's highest value", reads: ['setup.picture'], page: "the picture's thumbnail, measured", shape: ['stage/behind.ts', 'wire/pictureLight.ts'], missing: { says: 'the lowest limit until it is measured' }, pace: 'once', until: 'F6' },
  'set.bg.tint': { shows: 'Accent over the picture', reads: ['setup.tint'], shape: ['text'], missing: NO_PICTURE, pace: 'press', until: 'F6' },
  'set.bg.boxes': { shows: 'Boxes and lists, solid', reads: ['setup.panels'], shape: ['text'], missing: NO_PICTURE, pace: 'press', until: 'F6' },
  'set.bg.aircraft': { shows: 'My aircraft on the picture', reads: ['setup.pictureAircraft'], shape: ['text'], missing: NO_PICTURE, pace: 'press', until: 'F6' },
  'set.bg.skyonly': { shows: 'Only the sky in flight', reads: ['setup.plainInFlight', 'live.wallpaper'], shape: ['text'], missing: NO_PICTURE, pace: 'press', until: 'F6' },
  'set.tips': { shows: 'Show tips', reads: ['setup.tips'], shape: ['text'], missing: 'never', pace: 'press', until: 'F6' },
  'set.motion': { shows: 'Movement: full or less', reads: ['setup.lessMotion'], shape: ['text'], missing: 'never', pace: 'press', until: 'F6' },
  'set.charts': { shows: 'Show the Charts button', reads: ['setup.charts', 'plugins.states'], shape: ['text'], missing: { says: 'off' }, pace: 'press', until: 'F6' },

  'acct.rows': {
    shows: 'The accounts, each set up or not and signed in or not',
    reads: ['setup.airlineSite', 'setup.planner', 'setup.plannerName', 'setup.plannerProof', 'setup.plannerInBrowser', 'setup.network', 'setup.networkId', 'setup.traffic', 'setup.trafficUsage', 'setup.trafficLimit',
      'plugins.settings', 'plugins.keptKeys', 'live.sessions'],
    shape: ['stage/accounts.ts'], missing: { says: 'Not set up; a secret is "set" or "not set"' }, pace: 'press', until: 'F7',
  },
  'plg.rows': { shows: 'The plugins: name, what each gives, its state', reads: ['plugins.rows', 'plugins.states', 'plugins.reasons'], shape: ['stage/plugins.ts'], missing: { says: 'Failed, with its reason' }, pace: 'press', until: 'F7' },
  // The programs have their tick today. What C11 brings is the same press for every other plugin.
  'plg.use': { shows: 'The switch of a row', reads: ['plugins.ticked'], shape: ['text'], missing: { says: 'on' }, pace: 'press', newInCore: [{ source: 'catalogue.use', task: 'C11' }], until: 'F7' },
  'plg.version': { shows: "The plugin's version, and the program's own", reads: [], shape: ['text'], missing: 'hide', pace: 'open', newInCore: [{ source: 'Plugin.version', task: 'C12' }], until: 'F7' },
  'plg.off': { shows: '"plugin off" at a step, a value or a list', reads: ['plugins.states'], shape: ['stage/plugins.ts'], missing: 'hide', pace: 'snap', newInCore: [{ source: 'Snapshot.plugins', task: 'C11' }], until: 'F7' },
  'plg.need': { shows: 'The plugin this flight needs, which is off', reads: [], shape: ['stage/plugins.ts'], missing: 'hide', pace: 'snap', newInCore: [{ source: 'Snapshot.needs', task: 'C11' }], until: 'F7' },

  'first.steps': { shows: 'The stops and their fields', reads: ['setup.scenarios', 'setup.tools', 'setup.plannerName', 'setup.networkId', 'setup.airlineSite'], shape: ['setup.steps', 'setup.doneRows'], missing: 'never', pace: 'press', until: 'F4' },
  'first.found': { shows: 'The found apps', reads: ['setup.tools', 'setup.apps'], shape: ['setup.found'], missing: 'never', pace: 'press', until: 'F4' },
} as const satisfies Record<string, ValueRow>;
