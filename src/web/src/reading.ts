// Every sentence of a read, by the id a place names it with. `of` is what it is about. None has a full stop: each stands beside the ring that turns.
const sentences = {
  flights: () => 'Reading your flights in vAMSYS',
  aircraft: () => 'Reading the aircraft vAMSYS allows on this flight',
  jumpseat: (to?: string | null) => `Jumpseating to ${to} in vAMSYS`,
  whereabouts: () => 'Reading where vAMSYS has you',
  events: () => 'Reading events',
  airlineEvents: (airline?: string | null) => `Reading ${airline ?? 'your airline'}'s events in vAMSYS`,
  networkEvents: () => "Reading VATSIM's events",
  plan: () => 'Reading your plan from SimBrief',
  profiles: () => "Reading SimBrief's profiles",
  online: (net?: string | null) => `Reading ${net} for who is online here`,
  filedPlan: (net?: string | null) => `Reading ${net} for your flight plan`,
  history: () => 'Reading your VATSIM history',
  logbook: () => 'Reading your logbook',
  approaches: () => 'Reading your approaches',
  session: () => 'Checking',
  setup: () => 'Reading your setup',
  update: () => 'Checking for a new version',
  programs: () => 'Looking for apps on this PC',
  apps: () => 'Looking for your apps',
  report: () => 'Reading the details',
  // In the On VATSIM mark, where a word has to do.
  markOnline: () => 'Checking',
  markPlan: () => 'Looking for your flight plan',
};
export type ReadingId = keyof typeof sentences;

export const readingWords = (id: ReadingId, of?: string | null): string => sentences[id](of);

/** Said of the pilot's airlines when vAMSYS showed its "Virtual Airline Changed" page while they were read. */
export const AIRLINE_CHANGED = 'The airline was changed in vAMSYS. Reading again.';
