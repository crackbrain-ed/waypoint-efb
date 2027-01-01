// The place lines and tips and the settings of the notifications, word for word.

import { OFF_NETWORK } from './oldNames.ts';
import type { FlightKind } from './viewModel.ts';

export type PlaceId = 'fly' | 'flows' | 'logbook' | 'settings';

/** The place's name and its one line: always shown, it is the place's title. */
export const places: Record<Exclude<PlaceId, 'settings'>, { name: string; line: string }> = {
  fly: { name: 'Fly', line: 'Choose how you fly and which flight, then press Dispatch.' },
  flows: { name: 'Flows', line: 'What wayPoint does for this kind of flight, in order.' },
  logbook: { name: 'Logbook', line: 'Every flight you flew, and what they show over time.' },
};

/** Fly's line for each kind of flight. */
export const flyLines: Record<FlightKind, string> = {
  airline: 'Choose how you fly and which flight, then press Dispatch.', planned: 'Choose how you fly and your route, then press Dispatch.', free: 'Choose how you fly and where from, then press Dispatch.',
};

/** The "i" beside a control whose effect is not obvious. */
export const tips = {
  network: 'On: when you press Dispatch, wayPoint files your plan on VATSIM. Off: wayPoint does not file, and you file on VATSIM yourself.',
  planner: 'On: wayPoint fills in SimBrief, checks the values and generates the plan once. Off: you generate it there.',
  client: "On: once the sim is ready, wayPoint connects vPilot with your callsign through vPilot's plugin. Off: you press Connect in vPilot.",
  tracker: 'On: wayPoint starts the flight in Pegasus, completes it on stand and submits the report. Off: you do these in Pegasus.',
  actions: 'Account signs in to a service or changes its account. Swap takes another app for the same job. wayPoint keeps the change in your own copy of this flow.',
  apps: "Change sets when the app starts. Locate points wayPoint at an app the scan didn't find.",
  countdown: 'Counts down to the plan\'s off blocks time. It is a plan time, not a slot: nothing happens by itself at zero.',
  import: "wayPoint reads your past sessions from VATSIM's public data for your VATSIM ID. They are marked Imported and never used for landing or fuel notes.",
  tablet: 'A phone or tablet asks for the PIN before it shows anything.',
  pin: 'The PIN keeps others off wayPoint on this PC and on tablets. Only this PC can change or remove it.',
} as const;

/** Settings › Notifications. */
export const noteSettings = [
  { key: 'needsYou', title: 'Your turn', help: "Something only you can do, such as signing in to your airline's site. Open wayPoint goes straight to it." },
  { key: 'countdown', title: 'Before wayPoint connects', help: 'Before wayPoint connects or disconnects you. You can stop it on the notification.' },
  { key: 'flightDone', title: 'Flight done', help: 'The report was sent through Pegasus, with the landing rate and the air time.' },
  { key: 'updates', title: 'Updates', help: 'A newer wayPoint is out.' },
] as const;
/** The same page's second group, "In flight". */
export const flightNotes = [
  { key: 'atcAhead', title: 'ATC ahead', help: 'About 10 minutes before a sector with ATC online, and when you leave one.' },
  { key: 'atcOnline', title: 'ATC online or offline', help: 'At your airports and on the rest of your route.' },
  { key: 'atcMessages', title: 'ATC messages me', help: 'A controller writes to you, names your callsign or sends a SELCAL.' },
  { key: 'pilotMessages', title: 'A pilot messages me', help: 'Another pilot sends you a private message.' },
  { key: OFF_NETWORK, title: 'Connection to VATSIM lost', help: 'The connection ended during a flight and wayPoint did not end it.' },
  { key: 'away', title: "While I'm away", help: 'After Step away: before top of descent and before ATC.' },
  { key: 'landing', title: 'Your landing', help: 'The landing rate and G, once you taxi in.' },
  { key: 'topOfDescent', title: 'Top of descent', help: "5 minutes before it, by your plan and your speed." },
  { key: 'arrivalChanged', title: 'Arrival changed', help: 'A new ATIS at your destination with another runway or QNH.' },
  { key: 'standReady', title: 'Ready at the stand', help: 'Boarding and fuelling are done.' },
] as const;
export const noteFoot = 'Shown only when the wayPoint window is not in front.';
