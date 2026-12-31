// The other pages: Flows, Settings and the first start. Accounts and Plugins have their own file (plugins.ts).
import type { ValueRow } from '../rows.ts';

const NO_PICTURE = { says: 'the row is hidden without a picture' } as const;

export const pages = {
  'page.part': { shows: "In the place of a part with a fault in it: that it can't be shown", reads: [], page: 'the fault', shape: ['stage/sentence.ts'], missing: 'never', pace: 'open' },
  'flows.count': { shows: 'How many of the steps wayPoint does', reads: ['setup.flows', 'setup.featured', 'setup.featuredAt', 'live.status', 'live.start', 'live.active'], shape: ['stage/flows.ts'], missing: 'never', pace: 'press' },
  'flows.yours': { shows: 'What is left to the pilot', reads: ['setup.makesPlan', 'setup.books', 'setup.files', 'live.makesPlan', 'live.books', 'live.files', 'live.connects', 'live.handlesTracker', 'live.startsTools'], shape: ['stage/flows.ts'], missing: { says: 'You only press Dispatch.' }, pace: 'press' },
  'flows.step': { shows: 'A step: icon, name, app, switch', reads: ['setup.flows', 'plugins.rows'], shape: ['stage/flows.ts'], missing: { says: 'no plugin' }, pace: 'press' },
  'flows.options': { shows: "A step's options", reads: ['setup.apps', 'setup.starting', 'setup.closing', 'setup.closesAdministrators', 'setup.tracker', 'setup.client', 'setup.trafficEnding'], shape: ['stage/flows.ts'], missing: 'never', pace: 'press' },
  'flows.apps': { shows: 'The found apps: switch and order', reads: ['setup.apps', 'setup.appsHere', 'setup.appsLooked', 'setup.simListRead', 'setup.suggestedOrder', 'setup.tools', 'setup.detected', 'live.closingTools'], shape: ['stage/flows.ts'], missing: { says: 'Not found, with its mark' }, pace: 'press' },

  'set.theme': { shows: 'Theme', reads: [], page: 'the kept choice', shape: ['wire/keep.ts'], missing: { says: 'As Windows; Dark where the browser cannot say' }, pace: 'press' },
  'set.name': { shows: 'What wayPoint calls the pilot', reads: ['setup.callMe'], shape: ['text'], missing: { says: 'nothing; the row is not shown on a device' }, pace: 'press' },
  'set.bg.picture': { shows: 'Behind the page: the sky, the pictures, own pictures', reads: ['setup.picture', 'setup.ownPictures'], shape: ['stage/behind.ts'], missing: { says: 'the sky is chosen' }, pace: 'press' },
  'set.bg.show': { shows: 'How much of the picture shows through', reads: ['setup.strength'], shape: ['stage/behind.ts'], missing: NO_PICTURE, pace: 'press' },
  'set.bg.limit': { shows: "The slider's highest value", reads: ['setup.picture'], page: 'the picture itself, measured', shape: ['stage/behind.ts', 'wire/pictureLight.ts'], missing: { says: 'the lowest limit until it is measured' }, pace: 'once' },
  'set.bg.tint': { shows: 'Accent over the picture', reads: ['setup.tint'], shape: ['text'], missing: NO_PICTURE, pace: 'press' },
  'set.bg.boxes': { shows: 'Boxes and lists, solid', reads: ['setup.panels'], shape: ['text'], missing: NO_PICTURE, pace: 'press' },
  'set.bg.aircraft': { shows: 'My aircraft on the picture', reads: ['setup.pictureAircraft'], shape: ['text'], missing: NO_PICTURE, pace: 'press' },
  'set.bg.skyonly': { shows: 'Only the sky in flight', reads: ['setup.plainInFlight', 'live.wallpaper'], shape: ['text'], missing: NO_PICTURE, pace: 'press' },
  'set.tips': { shows: 'Show tips', reads: ['setup.tips'], shape: ['text'], missing: 'never', pace: 'press' },
  'set.motion': { shows: 'Movement: full or less', reads: ['setup.lessMotion'], shape: ['text'], missing: 'never', pace: 'press' },
  'set.charts': { shows: 'Show the Charts button', reads: ['setup.charts', 'plugins.states'], shape: ['text'], missing: { says: 'off' }, pace: 'press' },

  'first.steps': { shows: 'The stops and their fields', reads: ['setup.scenarios', 'setup.planner', 'setup.plannerName', 'setup.plannerProof', 'setup.network', 'setup.networkId', 'setup.airlineSite', 'setup.callMe', 'setup.books'], shape: ['stage/first.ts'], missing: 'never', pace: 'press' },
  'first.found': { shows: 'The found apps', reads: ['setup.tools', 'setup.apps', 'setup.detected', 'setup.flows', 'setup.starting'], shape: ['stage/first.ts'], missing: { says: 'No app found' }, pace: 'press' },
} as const satisfies Record<string, ValueRow>;
