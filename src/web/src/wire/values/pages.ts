// The other pages: Flows, Settings and the first start. Accounts and Plugins have their own file (plugins.ts).
import type { ValueRow } from '../rows.ts';

const NO_PICTURE = { says: 'the row is hidden without a picture' } as const;

export const pages = {
  'flows.count': { shows: 'How many of the steps wayPoint does', reads: ['setup.flows', 'setup.featured', 'setup.featuredAt', 'live.status', 'live.start', 'live.active'], shape: ['stage/flows.ts'], missing: 'never', pace: 'press' },
  'flows.yours': { shows: 'What is left to the pilot', reads: ['setup.makesPlan', 'setup.books', 'setup.files', 'live.makesPlan', 'live.books', 'live.files', 'live.connects', 'live.handlesTracker', 'live.startsTools'], shape: ['stage/flows.ts'], missing: { says: 'You only press Dispatch.' }, pace: 'press' },
  'flows.step': { shows: 'A step: icon, name, app, switch', reads: ['setup.flows', 'plugins.rows'], shape: ['stage/flows.ts'], missing: { says: 'plugin missing' }, pace: 'press' },
  'flows.options': { shows: "A step's options", reads: ['setup.apps', 'setup.starting', 'setup.closing', 'setup.tracker', 'setup.client', 'setup.trafficEnding'], shape: ['stage/flows.ts'], missing: 'never', pace: 'press' },
  'flows.apps': { shows: 'The found apps: switch and order', reads: ['setup.apps', 'setup.appsHere', 'setup.appsLooked', 'setup.simListRead', 'setup.suggestedOrder', 'setup.tools', 'setup.detected', 'live.closingTools'], shape: ['stage/flows.ts'], missing: { says: 'Not found, with its mark' }, pace: 'press' },

  'set.rows': {
    shows: 'Every setting', reads: ['setup.window', 'setup.notifications', 'pin.set', 'pin.lockAfter', 'phone.on', 'phone.address', 'reset.allowed', 'reset.reason', 'backup.on', 'backup.last', 'live.update'],
    shape: ['Settings.Settings'], missing: { says: 'a masked value stays masked' }, pace: 'press', until: 'F3',
  },
  'set.theme': { shows: 'Theme', reads: [], page: 'the kept choice', shape: ['wire/keep.ts'], missing: { says: 'As Windows; Dark where the browser cannot say' }, pace: 'press', until: 'F6' },
  'set.name': { shows: 'What wayPoint calls the pilot', reads: ['setup.callMe'], shape: ['text'], missing: { says: 'nothing; the row is not shown on a device' }, pace: 'press', until: 'F6' },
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

  'first.steps': { shows: 'The stops and their fields', reads: ['setup.scenarios', 'setup.tools', 'setup.plannerName', 'setup.networkId', 'setup.airlineSite'], shape: ['setup.steps', 'setup.doneRows'], missing: 'never', pace: 'press', until: 'F4' },
  'first.found': { shows: 'The found apps', reads: ['setup.tools', 'setup.apps'], shape: ['setup.found'], missing: 'never', pace: 'press', until: 'F4' },
} as const satisfies Record<string, ValueRow>;
