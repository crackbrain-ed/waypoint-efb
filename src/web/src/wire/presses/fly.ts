// The presses before a flight: the form, the airline's lists, the events.
import {
  listCalls, postAppsLater, postCheckPlan, postCheckSessions, postDone, postPlan, postSignIn, postStart, type StartRequest,
} from '../../answer.ts';
import { searchAirports } from '../../airports.ts';
import type { SessionSite } from '../../state.ts';
import type { PressRow } from '../rows.ts';

/** The first of the calls that a test's core may leave out. The page's own list has them all. */
const lists = listCalls as Required<typeof listCalls>;

export const fly = {
  // What is chosen in the form is held by the page until Dispatch sends it.
  'fly.pick.way': { on: 'Option in "Fly with"', does: 'choose how to fly', who: 'all', kind: 'box' },
  'fly.pick.net': { on: 'Choice "Network"', does: 'fly on the network or offline', who: 'all', kind: 'choice' },
  'fly.pick.where': { on: 'The field "where?"; an airport beside it', does: 'choose where to fly', who: 'all' },
  'fly.pick.from': { on: 'Option in "From"', does: 'choose where to start', who: 'all', kind: 'box' },
  'fly.pick.to': { on: 'Option in "To"', does: 'choose where to fly', who: 'all', kind: 'box' },
  'fly.pick.craft': { on: 'Option in "Aircraft"', does: 'choose the aircraft', who: 'all', kind: 'box' },
  'fly.pick.type': { on: 'Option in "Type"', does: "choose the planner's type of the aircraft", who: 'all', kind: 'box' },
  'fly.pick.time': { on: 'Option in "Off blocks"', does: 'choose when to leave', who: 'all', kind: 'box' },
  'fly.pick.call': { on: 'Option in "Callsign"', does: 'choose the callsign', who: 'all', kind: 'box' },
  'fly.pick.profile': { on: "Option in the planner's profile", does: 'choose the profile', who: 'all', kind: 'box' },
  'fly.swap': { on: 'Link "Swap From and To"', does: 'swap the two airports', who: 'all' },
  'fly.plan.use': { on: 'Link "Use this plan"', does: 'use the plan already made, or not', who: 'all' },
  'fly.ownRoute': { on: 'Button "Fly it with" the planner', does: 'go on with an own route to the same airport', who: 'all' },
  'fly.missing': { on: 'Quiet "Dispatch" while something is missing', does: 'open the box that is missing; send nothing', who: 'all' },
  'fly.dispatch': { on: 'Button "Dispatch"', does: 'start the flight', who: 'all', opens: 'may', snapshot: true, works: 'act.book', send: (typed: StartRequest) => postStart(typed) },
  'fly.checkPlan': { on: 'Link "Look for my plan"', does: "one read of the planner's latest plan", who: 'all', snapshot: true, send: () => postCheckPlan() },
  'fly.sessions': { on: 'The first screen, once a visit', does: 'look whether the pilot is signed in', who: 'all', snapshot: true, works: 'act.sessions', send: () => postCheckSessions() },
  'fly.signIn': { on: 'Button "Sign in"', does: "show the site's sign-in", who: 'all', opens: 'yes', snapshot: true, send: ({ site }: { site: SessionSite }) => postSignIn(site) },
  'fly.lists.read': { on: 'Opening the flight list; "Check again"', does: "read the airline's lists", who: 'all', works: 'act.lists', send: ({ again }: { again: boolean }) => lists.read(again) },
  'fly.lists.aircraft': {
    on: 'Choosing a flight', does: 'read its aircraft', who: 'all', works: 'act.lists', newest: true,
    each: ({ to, callsign, departs }: { to: string; callsign: string | null; departs: string | null; version: string }) => JSON.stringify([to, callsign, departs]),
    send: ({ to, callsign, departs, version }: { to: string; callsign: string | null; departs: string | null; version: string }) => lists.aircraft(to, callsign, departs, version),
  },
  'fly.lists.all': { on: 'Link "Show all flights"; "Only" an airport over the flights', does: 'list every flight of the airline again, not only those with the airport of an event', who: 'all' },
  'fly.events.first': { on: '"Focus", "Events", "Event + focus", "Events now" over the flights', does: 'list the flights with such an event first; none is hidden, and pressed again it is off', who: 'all' },
  'fly.lists.show': { on: 'Link "Show the window" while the flights are read', does: "show wayPoint's airline window", who: 'all', opens: 'yes', send: () => lists.show() },
  'fly.airline.open': { on: "The button that changes the booking at the airline's site; links to look at it or open it", does: 'open the site for the pilot; never a cancel', who: 'all', opens: 'yes', snapshot: true, send: () => lists.open() },
  'fly.airline.choose': { on: '"Open the window", where a switch of the airline needs the pilot', does: 'show the airline choice', who: 'all', opens: 'yes', send: () => lists.choose() },
  'fly.notices': { on: '"Open the NOTAMs", where the airline wants them read first', does: 'show them in wayPoint\'s window; it marks none', who: 'all', opens: 'yes', send: () => lists.notices() },
  // The map has no window here. The core marks the route as one that opens a window, so the tablet asks.
  'fly.airline.switch': { on: 'Option in "Fly with"', does: 'switch the airline', who: 'all', kind: 'box', opens: 'yes', works: 'act.switch', send: ({ id, name }: { id: string; name: string }) => lists.switchAirline(id, name) },
  // As fly.airline.switch. "It did not go through" opens nothing.
  'fly.jumpseat': { on: 'Button "Jumpseat"', does: 'move by jumpseat', who: 'all', opens: 'may', works: 'act.jumpseat', send: ({ icao, notThrough }: { icao: string; notThrough: boolean }) => lists.jumpseat(icao, notThrough) },
  'fly.jumpseat.other': { on: 'Link "Another airport"', does: 'choose another airport for the jumpseat, or not', who: 'all' },
  'fly.pick.jumpseat': { on: 'Option in "Jumpseat to"', does: 'choose the airport for the jumpseat', who: 'all', kind: 'box' },
  'fly.profiles.read': { on: 'Link "Check again" in the profile list', does: "read the planner's profiles", who: 'all', send: ({ type, registration }: { type: string; registration: string }) => lists.readProfiles(type, registration) },
  'fly.events.read.airline': { on: 'Link "Check again" in Events', does: "read the airline's events", who: 'all', send: ({ again }: { again: boolean }) => lists.readEvents(again) },
  'fly.events.read.network': { on: 'Link "Check again" in Events', does: "read the network's events", who: 'all', send: () => lists.readNetworkEvents() },
  'fly.airports.find': { on: 'Typing in an airport list', does: 'search airports', who: 'all', newest: true, each: ({ typed }: { typed: string }) => typed, send: ({ typed }: { typed: string }) => searchAirports(typed) },
  'fly.reportSent': { on: 'Button "It\'s sent"', does: 'end the reminder', who: 'all', snapshot: true, send: ({ flight }: { flight: string }) => postPlan(flight, { type: 'reportSent' }) },
  'fly.withoutReport': { on: 'Link "Finish without it" at the reminder', does: 'end the reminder: that flight has no report', who: 'all', snapshot: true, send: ({ flight }: { flight: string }) => postDone(flight, true) },
  'fly.recent.all': { on: 'Link "All flights"', does: 'open the Logbook', who: 'all' },
  'fly.openTracker': { on: "Button that opens the tracker", does: "bring the tracker's window forward, or start it", who: 'all', opens: 'yes', snapshot: true, send: ({ flight }: { flight: string }) => postPlan(flight, { type: 'trackerOpen' }) },
  'fly.apps.show': { on: 'Link "Show in Flows" at the line about newer versions of the apps', does: "open the first one's row in Flows", who: 'pc' },
  'fly.apps.later': { on: 'Link "Not now" at that line', does: "hide it for this flow's newer versions until the next start", who: 'all', snapshot: true, send: ({ scenario }: { scenario: string }) => postAppsLater(scenario) },

} as const satisfies Record<string, PressRow>;
