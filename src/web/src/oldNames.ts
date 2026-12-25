// The names with a product's word that the core still answers with and takes, from before there were plugins, and what the page calls
// the four of its own flights until the catalogue is there. The page's tables go by the role of each. The test of the products' words
// (tests/WayPoint.Tests/Plugins/ProductWordTests.cs) knows each name here, with its reason. The names in SAME_HARDWARE and
// OPTIONS_EXAMPLE are of programs on the PC that no plugin has, so that test does not look for them.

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

/** Two versions of one maker's program, by id and name: one added by hand before wayPoint knew it goes by its name. */
export const SAME_HARDWARE = [['simapppro', 'SimAppPro'], ['simapppro2', 'SimAppPro2']] as const;
/** The example beside the start options of an app. */
export const OPTIONS_EXAMPLE = { app: 'ReShade', file: 'inject64.exe', needs: 'FlightSimulator2024.exe' } as const;

export const PROFILES = '/api/simbrief/profiles';

/** Before the catalogue is there: nothing flickers. */
export const UNTIL_TOLD = { airline: 'vAMSYS', planner: 'SimBrief', network: 'VATSIM', client: 'vPilot' } as const;
