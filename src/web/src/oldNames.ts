// The names with a product's word that the core still answers with and takes, from before there were plugins, and what the page calls
// the four of its own flights until the catalogue is there. The page's tables go by the role of each. The test of the products' words
// (tests/WayPoint.Tests/Plugins/ProductWordTests.cs) knows each name here, with its reason.

export const ASK = {
  startWeather: 'startActiveSky', startClient: 'startVpilot', startTracker: 'startPegasusApp',
  refresh: 'refreshPegasus', start: 'startPegasus', complete: 'completePegasus',
} as const;

export const SCENARIO = {
  airlineOnline: 'vamsysVatsim', airlineOffline: 'vamsysOffline', plannedOnline: 'simbriefVatsim', plannedOffline: 'simbriefOffline',
} as const;

/** The setup's steps, and the sites the pilot signs in to. */
export const SITE = { airline: 'vamsys', planner: 'simbrief', network: 'vatsim' } as const;
export const KEY = { save: 'fr24', usage: 'fr24/usage', ceiling: 'fr24-ceiling' } as const;

/** The switch of the notification that the connection is lost. */
export const OFF_NETWORK = 'offVatsim';
/** Why the tracker's program is left open. */
export const TRACKER_CANT_TELL = 'pegasusCantTell';

export const PROFILES = '/api/simbrief/profiles';

/** Before the catalogue is there: nothing flickers. */
export const UNTIL_TOLD = { airline: 'vAMSYS', planner: 'SimBrief', network: 'VATSIM', client: 'vPilot' } as const;
