// The lines and tips that name a product (tips.ts), by its job: with the shipped catalogue they read as there. Flows, Settings and the
// first page draw them from here, each behind "Show tips" as today.
export const namedTips = {
  book: 'Choose how you fly, press Dispatch, book in {airline}.',
  network: 'On: when you press Dispatch, wayPoint files your plan on {network}. Off: wayPoint does not file, and you file on {network} yourself.',
  planner: 'On: wayPoint fills in {planner}, checks the values and presses Generate Flight once. Off: you press it there.',
  client: "On: once the sim is ready, wayPoint connects {client} with your callsign through {client}'s plugin. Off: you press Connect in {client}.",
  tracker: 'On: wayPoint starts the flight in {tracker}, completes it on stand and submits the report. Off: you do these in {tracker}.',
  import: "wayPoint reads your past sessions from {network}'s public data for your {network} ID. They are marked Imported and never used for landing or fuel notes.",
  flightDone: 'The report was sent through {tracker}, with the landing rate and the flight time.',
  offNetwork: 'Connection to {network} lost',
} as const;
