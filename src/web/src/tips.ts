// The place lines, hints and tips of content-guide §28 and the settings of §29, word for word, apart from the example
// aircraft in "wayPoint needs you" (the guide names the frames' example, which sources never do). tips.test.ts checks them.

import { OFF_NETWORK } from './oldNames.ts';
import type { FlightKind } from './viewModel.ts';

export type PlaceId = 'fly' | 'flows' | 'logbook' | 'settings';

/** The place's name and its one line: always shown, it is the place's title. */
export const places: Record<PlaceId, { name: string; line: string }> = {
  fly: { name: 'Fly', line: 'Choose how you fly, pick the flight, press Dispatch.' },
  flows: { name: 'Flows', line: 'What wayPoint does for this kind of flight, in order.' },
  logbook: { name: 'Logbook', line: 'Every flight you flew, and what they show over time.' },
  settings: { name: 'Settings', line: 'Accounts, plugins, look, window, notifications, phone and reset.' },
};

/** Fly's line for each kind of flight. */
export const flyLines: Record<FlightKind, string> = {
  airline: 'Choose how you fly, pick the flight, press Dispatch.', planned: 'Choose how you fly, set the route, press Dispatch.', free: 'Choose how you fly, say where from, press Dispatch.',
};

/** The airline's line while the pilot books. */
export const bookLine = 'Choose how you fly, press Dispatch, book in vAMSYS.';

/** One muted line on a step. Hidden while Show tips is off. */
export const hints = {
  routes: 'Press one to fill in From and To.',
  to: 'Type the airport you fly to. Its name shows when wayPoint knows it.',
  aircraft: 'Allowed on this flight. Your last one comes first.',
  simAircraft: 'The liveries found in your sim.',
  noflight: 'Pick a flight first. The aircraft allowed on it show here.',
  busy: 'You can leave this screen. wayPoint keeps going and opens the flight when it is ready.',
} as const;

/** The "i" beside a control whose effect is not obvious. */
export const tips = {
  network: 'On: when you press Dispatch, wayPoint files your plan on VATSIM. Off: wayPoint does not file, and you file on VATSIM yourself.',
  planner: 'On: wayPoint fills in SimBrief, checks the values and presses Generate Flight once. Off: you press it there.',
  client: "On: once the sim is ready, wayPoint connects vPilot with your callsign through vPilot's plugin. Off: you press Connect in vPilot.",
  tracker: 'On: wayPoint starts the flight in Pegasus, completes it on stand and submits the report. Off: you do these in Pegasus.',
  actions: 'Account signs in to a service or changes its account. Swap picks another app for the same job; wayPoint keeps the change in your own copy of this flow.',
  apps: "Change sets when the app starts. Locate points wayPoint at an app the scan didn't find.",
  countdown: 'Counts down to the plan\'s off blocks time. It is a plan time, not a slot: nothing happens by itself at zero.',
  import: "wayPoint reads your past sessions from VATSIM's public data for your VATSIM ID. They are marked Imported and never used for landing or fuel notes.",
  tablet: 'If you set a PIN, a tablet asks for it before it shows anything. A tablet can never take the PIN away.',
  pin: 'The PIN keeps others off wayPoint on this PC and on tablets. Only this PC can change it or take it away.',
} as const;

/** Settings › Notifications, content-guide §29. */
export const noteSettings = [
  { key: 'needsYou', title: 'wayPoint needs you', help: 'Something only you can do, such as importing the plan in your aircraft. Open wayPoint goes straight to it.' },
  { key: 'countdown', title: 'Countdown starting', help: 'Before wayPoint connects or starts something by itself. Stop is on the notification.' },
  { key: 'flightDone', title: 'Flight done', help: 'The report was sent through Pegasus, with the landing rate and the flight time.' },
  { key: 'updates', title: 'Updates', help: 'A newer wayPoint is out.' },
] as const;
/** The same page's second group, "In flight". */
export const flightNotes = [
  { key: 'atcAhead', title: 'ATC ahead', help: 'About 10 minutes before a sector with ATC online, and when you leave one.' },
  { key: 'atcOnline', title: 'ATC online or offline', help: 'A station on the rest of your route or at your airports comes or goes.' },
  { key: 'atcMessages', title: 'ATC messages me', help: 'A controller writes to you, names your callsign or sends a SELCAL.' },
  { key: OFF_NETWORK, title: 'Connection to VATSIM lost', help: 'The connection ended during a flight and wayPoint did not end it.' },
  { key: 'away', title: "While I'm away", help: 'After Step away: before top of descent and before ATC.' },
] as const;
export const noteFoot = 'Shown only when the wayPoint window is not in front.';
