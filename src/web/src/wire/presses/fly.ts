// The presses before a flight: the form, the airline's lists, the events.
import {
  getDebrief, listCalls, postCheckPlan, postCheckSessions, postPlan, postSignIn, postStart, type StartRequest,
} from '../../answer.ts';
import { searchAirports } from '../../airports.ts';
import type { PcPage } from '../../onThePc.ts';
import type { SessionSite } from '../../state.ts';
import type { PressRow } from '../rows.ts';

/** The first of the calls that a test's core may leave out. The page's own list has them all. */
const lists = listCalls as Required<typeof listCalls>;
interface Page { page: PcPage }

export const fly = {
  'fly.dispatch': { on: 'Button "Dispatch"', does: 'start the flight', who: 'all', opens: 'may', snapshot: true, works: 'act.book', send: (typed: StartRequest) => postStart(typed), until: 'E9a' },
  'fly.checkPlan': { on: 'Link "Plan already made?"', does: "one read of the planner's latest plan", who: 'all', snapshot: true, send: () => postCheckPlan(), until: 'E9a' },
  'fly.sessions': { on: 'The first screen, once a visit', does: 'look whether the pilot is signed in', who: 'all', snapshot: true, works: 'act.sessions', send: () => postCheckSessions(), until: 'E9a' },
  'fly.signIn': { on: 'Button "Sign in"', does: "show the site's sign-in", who: 'all', opens: 'yes', snapshot: true, send: ({ site }: { site: SessionSite }) => postSignIn(site), until: 'E9b' },
  'fly.lists.read': { on: 'Opening the flight list; "Read again"', does: "read the airline's lists", who: 'all', works: 'act.lists', send: ({ again }: { again: boolean }) => lists.read(again), until: 'E9a' },
  'fly.lists.aircraft': {
    on: 'Choosing a flight', does: 'read its aircraft', who: 'all', works: 'act.lists', newest: true,
    each: ({ to, callsign, departs }: { to: string; callsign: string | null; departs: string | null; version: string }) => JSON.stringify([to, callsign, departs]),
    send: ({ to, callsign, departs, version }: { to: string; callsign: string | null; departs: string | null; version: string }) => lists.aircraft(to, callsign, departs, version), until: 'E9a',
  },
  'fly.lists.show': { on: "The button that opens the airline's site", does: "show wayPoint's airline window", who: 'all', opens: 'yes', send: () => lists.show(), until: 'E9b' },
  'fly.airline.open': { on: "The link that changes it at the airline's site", does: 'open the site for the pilot; never a cancel', who: 'all', opens: 'yes', snapshot: true, send: () => lists.open(), until: 'E9b' },
  'fly.airline.choose': { on: 'Option "Another airline"', does: 'show the airline choice', who: 'all', opens: 'yes', send: () => lists.choose(), until: 'E9a' },
  // The map has no window here. The core marks the route as one that opens a window, so the tablet asks.
  'fly.airline.switch': { on: 'Option in "Fly with"', does: 'switch the airline', who: 'all', kind: 'box', opens: 'yes', works: 'act.switch', send: ({ id, name }: { id: string; name: string }) => lists.switchAirline(id, name), until: 'E9a' },
  // As fly.airline.switch. "It did not go through" opens nothing.
  'fly.jumpseat': { on: 'Button "Jumpseat"', does: 'move by jumpseat', who: 'all', opens: 'may', works: 'act.jumpseat', send: ({ icao, notThrough }: { icao: string; notThrough: boolean }) => lists.jumpseat(icao, notThrough), until: 'E9b' },
  'fly.profiles.read': { on: 'Link "Read again" in the profile list', does: "read the planner's profiles", who: 'all', send: ({ type, registration }: { type: string; registration: string }) => lists.readProfiles(type, registration), until: 'E9a' },
  'fly.events.read.airline': { on: 'Link "Read again" in Events', does: "read the airline's events", who: 'all', send: ({ again }: { again: boolean }) => lists.readEvents(again), until: 'E13' },
  'fly.events.read.network': { on: 'Link "Read again" in Events', does: "read the network's events", who: 'all', send: () => lists.readNetworkEvents(), until: 'E13' },
  'fly.airports.find': { on: 'Typing in an airport list', does: 'search airports', who: 'all', newest: true, each: ({ typed }: { typed: string }) => typed, send: ({ typed }: { typed: string }) => searchAirports(typed), until: 'E9a' },
  'fly.reportSent': { on: 'Link "It\'s sent"', does: 'end the reminder', who: 'all', snapshot: true, send: ({ flight }: { flight: string }) => postPlan(flight, { type: 'reportSent' }), until: 'E9b' },
  'fly.openTracker': { on: "Button that opens the tracker", does: "bring the tracker's window forward", who: 'all', opens: 'yes', snapshot: true, send: ({ flight }: { flight: string }) => postPlan(flight, { type: 'trackerOpen' }), until: 'E9b' },

  'evt.open': { on: "The foot's line; the link beside \"Set by\"", does: 'open the events page', who: 'all', until: 'E13' },
  'evt.back': { on: 'The way back', does: 'back to Fly', who: 'all', until: 'E13' },
  'evt.all': { on: 'Choice "All events", "Only my airports"', does: "filter the network's list", who: 'all', kind: 'choice', until: 'E13' },
  'evt.pick': { on: 'An airport on the globe or in a row', does: 'show its events and turn the globe', who: 'all', until: 'E13' },
  'evt.flights': { on: '"Flights to" an airport', does: 'back to the first screen with the airport chosen', who: 'all', until: 'E13' },
  'evt.site': { on: "An event's name", does: "open the event's page outside wayPoint", who: 'all', opens: 'yes', leads: ({ page }: Page) => page, until: 'E13' },

  'ins.last.open': { on: '"Open debrief"', does: "open the last flight's debrief", who: 'all', newest: true, each: ({ flight }: { flight: string }) => flight, send: ({ flight }: { flight: string }) => getDebrief(flight), until: 'H1' },
  'ins.20.pick': { on: 'A chosen flight', does: 'open its debrief', who: 'all', newest: true, each: ({ flight }: { flight: string }) => flight, send: ({ flight }: { flight: string }) => getDebrief(flight), until: 'H2' },
  'log.open': { on: 'A flight row', does: 'open its debrief', who: 'all', newest: true, each: ({ flight }: { flight: string }) => flight, send: ({ flight }: { flight: string }) => getDebrief(flight), until: 'F2' },
} as const satisfies Record<string, PressRow>;
