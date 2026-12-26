// The events: the line in the foot, the link on Fly, and the page.
import type { ValueRow } from '../rows.ts';

export const events = {
  'evt.foot': { shows: "The event above the airport's name in the foot", reads: ['events.airline', 'events.network', 'live.departureTime', 'live.landingAbout'], shape: ['stage/events.ts', 'events.passLines'], missing: { says: 'no line' }, pace: 'press' },
  'evt.notes': { shows: 'What each event means for the flight, while Dispatch runs', reads: ['events.airline', 'events.network', 'live.departureTime', 'live.start'], shape: ['stage/events.ts', 'events.passLines'], missing: 'hide', pace: 'press' },
  'evt.link': { shows: 'The link to the events, with how many', reads: ['events.airline', 'events.network'], shape: ['stage/events.ts', 'events.current', 'events.onNow'], missing: { says: 'Events' }, pace: 'press' },
  'evt.airline': { shows: "The airline's list", reads: ['events.airline'], shape: ['events.startsWords', 'events.periodWords', 'EventsPanel.kindWords'], missing: { says: 'a part that is not given is left out' }, pace: 'press' },
  'evt.network': { shows: "The network's list, with its sentences for none and for more elsewhere", reads: ['events.network'], shape: ['events.relevant', 'events.networkFor', 'events.servedAirports'], missing: { says: "today's sentences" }, pace: 'press' },
  'evt.read': { shows: 'When each was read', reads: ['events.airlineReadAt', 'events.networkReadAt'], shape: ['events.readTime'], missing: { says: 'Not read yet.' }, pace: 'press' },
  'evt.state': { shows: 'How each list stands, with its press', reads: ['events.airlineAt', 'events.networkAt', 'events.airlineLimit'], shape: ['events.eventsStates', 'events.airlineState'], missing: 'never', pace: 'press' },
  'evt.globe': { shows: "The events' airports and lines on the globe, and those not on it", reads: ['events.places', 'events.airline', 'events.network'], shape: ['stage/events.ts'], missing: { says: 'listed under the globe' }, pace: 'press' },
  'evt.way': { shows: 'What counts for the flight, at its two airports', reads: ['events.airline', 'events.network', 'live.landingAbout'], shape: ['stage/events.ts'], missing: 'hide', pace: 'press' },
} as const satisfies Record<string, ValueRow>;
