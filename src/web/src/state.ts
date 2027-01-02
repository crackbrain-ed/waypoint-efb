import type { ScenarioId } from './viewModel.ts';
export type StageId = 'prepare' | 'taxiOut' | 'climb' | 'cruise' | 'descent' | 'approach' | 'taxiIn' | 'onStand';

/** Why the core gives no value: the sim is off, the aircraft doesn't tell it, it reads 0 and nothing showed that the aircraft drives it, or, for the name of the flaps, the aircraft names no positions. */
export type ValueReason = 'simOff' | 'notReported' | 'notDriven' | 'noNames';
export interface Value {
  value: number | string | boolean | null;
  state: 'ok' | 'stale' | 'unavailable';
  at: string | null;
  reason: ValueReason | null;
}

export interface Interruption {
  cause: 'simClosed' | 'flightReplaced' | 'coreRestart';
  at: string;
  recordingSince: string | null;
  stageBefore: StageId | null;
  resumeWaiting: boolean;
  onEnd: 'nothing' | 'dropped' | 'newFlight';
  keptSince: string | null;
  keptFlights: number;
  droppedSince: string | null;
  lastSeen: LastSeen | null;
  resumeWaits: boolean;
  resumeSplits: boolean;
  /** This and the next two are from before the interruption only: what End keeps. */
  offBlocksAt: string | null;
  landedAt: string | null;
  firstStage: StageId | null;
  /** While the aircraft in the sim is too far from the flight to be its own. */
  elsewhere?: { airport: string | null; nm: number; seenInAir: boolean };
  /** The question is not asked yet, as the pilot is busy: when it comes at the latest. */
  heldUntil?: string;
}

/** Going back to the departure, or to another airport than booked. */
export type GoingKind = 'back' | 'elsewhere';
export type GoingPress = 'yes' | 'no' | 'other' | 'undo';
/** `at`: when it was seen. It names the question that a yes or a no answers. */
export interface GoingAsk { kind: GoingKind; airport: string; name: string | null; at: string; answers: ('yes' | 'other' | 'no')[]; /** Elsewhere: those a yes can name, the likeliest first. */ airports?: { icao: string; name: string | null }[]; allAhead?: boolean }
/** Where the pilot said it goes. `seenAt` is null where they said it first. */
export interface GoingTo { kind: GoingKind; airport: string; name: string | null; booked: string; seenAt: string | null; saidAt: string; /** The stage it was in then. */ stage?: string }

export interface LastSeen {
  at: string;
  latitude: number | null;
  longitude: number | null;
  altitudeFt: number | null;
  pressureAltitudeFt: number | null;
  headingMagneticDeg: number | null;
  groundSpeedKt: number | null;
}

export interface Touchdown {
  at: string;
  /** Positive. Null with pitch and bank when the sim's values weren't seen to change. */
  rateFpm: number | null;
  pitchDeg: number | null;
  bankDeg: number | null;
  fuelKg: number | null;
  windFromDeg: number | null;
  windSpeedKt: number | null;
  /** The highest G reading at the contact. Null on flights recorded without it. */
  peakG: number | null;
  /** The figure of the landing, with two decimals, and its word by the type's limit. Both null together, with `gReason`. */
  g: number | null;
  word: LandingWord | null;
  gReason: Reason | null;
  /** Null without a `g`. */
  limit: LandingLimit | null;
}

/** Given by the core alone (`Insights/Touchdown.cs`). */
export type LandingWord = 'soft' | 'good' | 'firm' | 'hard';
/** From which G a landing on the type is hard. `general`: wayPoint has no figure for the type. */
export interface LandingLimit { g: number; source: string; quality: 'official' | 'good' | 'medium' | 'weak' | 'general'; general: boolean }

/** Worked out by the core from the recorded samples; null means can't tell. */
export interface Figures {
  readable: boolean;
  offBlocksAt: string | null;
  takeOffAt: string | null;
  landedAt: string | null;
  onBlocksAt: string | null;
  distanceNm: number | null;
  trackDeg: number | null;
  approachLowestFt: number | null;
  touchdown: Touchdown | null;
  fuelUsedKg: number | null;
  /** When slew was on between the take-off and the landing; left out where it never was. */
  slew?: SimStretch;
  /** When the sim ran at another rate than 1, from off blocks to on blocks. `rate`: the highest; `varied`: it had others too. */
  simRate?: SimStretch & { rate: number; varied: boolean };
}

/** `broken`: not all the time from the one to the other. */
export interface SimStretch { from: string; to: string; broken: boolean }

export interface ProfilePoint {
  at: string;
  heightFt: number | null;
  altitudeFt: number | null;
  pressureAltitudeFt: number | null;
  onGround: boolean | null;
}

export interface Profile {
  points: ProfilePoint[];
  gaps: { from: string; to: string }[];
}

/** What was typed when Start was pressed. */
export interface Start { scenario: string; from: string; to: string | null; at: string }

/** The end of a flight that did not go as planned. `airport`: null away from any airport, in the air, or where it is not known. */
export interface Ended { kind: 'returned' | 'diverted' | 'awayFromAirport' | 'stoppedInFlight' | 'stoppedAfterLanding'; airport: string | null }

export type EndIs = 'open' | 'interrupted' | 'arrived' | 'returned' | 'diverted' | 'awayFromAirport' | 'endedAt' | 'notKnown' | 'notFlown' | 'stoppedInFlight' | 'stoppedAfterLanding' | 'endedElsewhere' | 'endedIncomplete';
export type ReportIs = 'notSent' | 'mayBeSent' | 'sent' | 'none';
/** The ends a pilot can say. */
export type EndAs = 'arrived' | 'returned' | 'diverted' | 'stopped';
/** How a flight ended, as wayPoint saw it and as the pilot corrected it. */
export interface EndTold {
  seen: { kind: EndIs; airport: string | null; report: ReportIs | null; reportBy: 'wayPoint' | 'pilot' | 'trackerLog' | null };
  /** Where it was going. */
  to: string | null;
  /** The report can be corrected too. */
  reportToo: boolean;
  /** Left out where nothing was corrected. A null in it is as it was seen. */
  said?: { kind: EndIs | null; airport: string | null; report: ReportIs | null; at: string };
}

export interface RecentFlight {
  id: string;
  status: 'completed' | 'incomplete';
  from: string | null;
  to: string | null;
  aircraft: string | null;
  startedAt: string;
  onBlocksAt: string | null;
  endedAt: string | null;
  lastStage: StageId | null;
  /** Left out for a flight that began by itself. */
  scenario?: string;
  /** Left out where it ended as planned, and where nobody can say. */
  ended?: Ended;
}

export interface Debrief {
  /** Left out while the question at its end is open, and by an older core. */
  end?: EndTold;
  /** Left out where it ended as planned, and where nobody can say. */
  ended?: Ended;
  /** The real flight of the booked route and how this one differed. */
  real?: RealDebrief;
  id: string;
  aircraft: string | null;
  source: string;
  startedAt: string;
  endedAt: string | null;
  start: Start | null;
  figures: Figures;
  topOfClimbAt: string | null;
  topOfDescentAt: string | null;
  profile: Profile;
  plan?: DebriefPlan | null;
  /** The highest level flown for a while, in feet of pressure altitude. */
  flownLevelFt?: number | null;
  /** The stretches flown off VATSIM, oldest first. Absent from an older core. */
  aways?: AwayStretch[];
  /** The draft the scores below were worked out with. */
  method: string;
  metrics: Record<string, Metric>;
  landing: Score | null;
  flight: Score | null;
  gates: Gate[];
  notes: Note[];
  /** The short lines every page says about this flight, made in the core (`Insights/FlightWords.cs`). Null: not recorded. */
  words?: FlightWords | null;
  /** The flight summary, as on the parked flight's page. */
  summary?: Brief | null;
  band?: { from: number; to: number } | null;
  limits?: Limits | null;
  /** `number`: which flight on this type this one is. */
  type?: { name: string | null; number: number } | null;
  /** Only on the first flight ever. */
  first?: { landedAt: string | null; registration: string | null; connected: boolean } | null;
  approach?: Approach | null;
  /** The take-offs that were rejected, oldest first. `topKt` is null unless the whole roll was read, `runway` where it was not read. */
  rejected?: { at: string; topKt: number | null; runway: string | null }[];
  /** As `goArounds` of the flight. */
  goArounds?: (string | null)[];
  /** Null where its end was not seen. */
  emergencies?: { from: string; to: string | null; by: Emergency['by'] }[];
  /** As `keptPlaces` of the flight. */
  keptPlaces?: KeptPlace[];
  goingTo?: GoingTo;
}

export interface Emergency {
  from: string; by: 'pilot' | 'network'; none?: 'noPlace' | 'noList' | 'noneNear' | null;
  /** The nearest first. The wind has the time of its report. `small`: neither a large nor a medium airport. */
  nearest: { icao: string; name: string | null; nm: number; small?: true; runway: string | null; lengthFt: number | null; wind: { fromDeg: number | null; kt: number; gustKt: number | null; at: string } | null }[];
}

/** One line made in the core from values (`Plans/FlightBrief.cs`); it reads before, strong, text. */
export interface BriefLine { id: string; text: string; before: string | null; strong: string | null; warn: boolean; more?: string[] }
export interface BriefRow { id: string; name: string; value: string; plan: boolean; warn: boolean }
export interface Brief { kind: 'flight' | 'arrival' | 'summary'; lines: BriefLine[]; rows: BriefRow[]; foot: string | null }
/** The warned stretch of the route ahead, in cruise; `fromNm` 0 while the aircraft is in it. */
export interface WarningAhead { kind: 'storms' | 'turbulence'; near: string | null; fromNm: number; toNm: number; text: string }

/** The weather up to the next gate, in climb and cruise (WayPoint.Core/Session/Snapshot.cs). Absent where the aircraft can't be placed on the plan route. */
export interface SectorWeather {
  gate: 'topOfClimb' | 'topOfDescent' | 'landing';
  /** The plan's winds at the next few waypoints and at the gate; `TOC` and `TOD` for the tops. Null where the plan gives none at the gate. */
  winds: { ident: string; fromDeg: number | null; kt: number | null }[];
  /** How many waypoints before the gate are not among them. */
  more: number;
  /** Those that are not over. `aheadNm` 0 while the aircraft is in it; `from` null once it holds. */
  warnings: { kind: 'storms' | 'turbulence'; near: string | null; aheadNm: number; from: string | null; until: string; topFt: number | null; levelTold: boolean }[];
  /** `whole`: only then "none" may be said. `over`: there were some on this stretch, and all are over. */
  read: 'whole' | 'part' | 'over' | 'none';
  readAt: string | null;
}

export interface FlightWords { landing: string | null; stable: string | null; times: string | null; airTime: string | null }

/** Why something can't be told: `Insights/Reasons.cs`. */
export type Reason =
  | 'noRunwayData' | 'noTouchdown' | 'touchdownUnseen' | 'notRecorded' | 'neverMoved' | 'noGlideSlope' | 'needleAtStop' | 'gap' | 'simRate'
  | 'notAsPlanned' | 'slew' | 'beganBelow' | 'windowShort' | 'noPlan' | 'noPlanTimes' | 'noPlanWind' | 'noWind' | 'noTakeOff' | 'noTops' | 'online'
  | 'noSchedule' | 'noTimes' | 'goAroundTime' | 'fuelUnproven' | 'unreadable' | 'planUnread' | 'noRunwayMatch' | 'noPlaceHere' | 'placeUnsure' | 'runwayUnsure' | 'before1016'
  | 'notKept' | 'notRead' | 'notThere' | 'otherWay' | 'sceneryBeside';
/** `touchdown` is judged by the G; with `g` missing, by the landing rate. */
export type PartId = 'stable' | 'touchdown' | 'attitude' | 'aiming' | 'centreline' | 'plan' | 'airTime' | 'onTime' | 'fuel';
export type CheckId = 'speed' | 'sink' | 'sinkSteady' | 'flaps' | 'gear' | 'path';
/** What a counted part could not look at. */
export type MissingId =
  | 'flaps' | 'gear' | 'path' | 'gate1000' | 'gate500' | 'g' | 'pitch' | 'bank' | 'climb' | 'descent' | 'levels' | 'offBlocks' | 'onBlocks';
export type NoteTopic = 'goAround' | 'stableBoth' | 'inBand' | 'slowEarlier' | 'descentLate';

export interface Metric { value: number | null; unit: string | null; confidence: string; reason: Reason | null }
export interface Part { id: PartId; max: number; points: number | null; reason: Reason | null; missing: MissingId[] }
export interface Score {
  id: 'landing' | 'flight';
  state: 'scored' | 'partsOnly' | 'none';
  number: number | null;
  counted: number;
  of: number;
  parts: Part[];
}
export interface Gate { feet: number; stable: boolean | null; reason: Reason | null; checks: { id: CheckId; ok: boolean | null; reason: Reason | null }[] }
export interface Note {
  kind: 'good' | 'try';
  topic: NoteTopic;
  values: Record<string, number>;
  history: 'firstFlight' | 'tonightOnly' | 'lastFive' | 'streak' | 'allRecent' | null;
  count: number | null;
  ofLast: number | null;
}
/** `gMax`: up to this G a touchdown has full marks; the type's own limit is in `Touchdown.limit`. */
export interface Limits {
  pitchMinDeg: number; pitchMaxDeg: number; bankMaxDeg: number; gMax: number; levelFt: number; needleShare: number; speedChangeKt: number;
  /** Between the fastest and the slowest, and the sink rate with its own. */
  speedSpreadKt: number; sinkFpm: number; sinkSpreadFpm: number;
  /** A landing judged by its rate has no points from here on. */
  rateNoneFpm: number;
  /** Feet past the threshold and off the centreline. A place that is "about" has `aboutAlong` and `aboutAcross` feet of room at each limit. */
  place: {
    aimingNoneFrom: number; aimingFullFrom: number; aimingFullTo: number; aimingNoneTo: number;
    centrelineFull: number; centrelineNone: number; aboutAlong: number; aboutAcross: number;
  };
}
/** A point with no values marks a gap in the recording. */
export interface ApproachPoint {
  distanceNm: number;
  heightFt: number | null;
  speedKt: number | null;
  sinkFpm: number | null;
  flaps: number | null;
  gearDown: boolean | null;
}
export interface Approach {
  points: ApproachPoint[];
  touchdownRateFpm: number | null;
  reason: Reason | null;
  /** Why no point has a flap position or a gear reading. */
  flapsReason?: Reason | null;
  gearReason?: Reason | null;
}

export interface PlanTimes {
  offBlocks: string | null;
  takeOff: string | null;
  topOfClimb: string | null;
  topOfDescent: string | null;
  landing: string | null;
  onBlocks: string | null;
}

export interface PlanFix {
  ident: string;
  lat: number | null;
  lon: number | null;
  altitudeFt: number | null;
  minutesFromTakeOff: number | null;
}

export interface Plan {
  requestId: string;
  madeAt: string;
  pickedAt: string;
  from: string;
  to: string;
  originPlaced: boolean;
  alternate: string | null;
  callsign: string | null;
  aircraftIcao: string | null;
  registration: string | null;
  initialAltitudeFt: number | null;
  blockFuelKg: number | null;
  takeoffFuelKg: number | null;
  landingFuelKg: number | null;
  /** As the planner states it. Null where it states none: never worked out from the other figures. */
  tripFuelKg: number | null;
  paxCount: number | null;
  /** The plan was made in pounds: the page shows every weight of its flight in them (wire/format.ts). */
  converted: boolean;
  times: PlanTimes;
  fixes: PlanFix[];
  /** The plan's own runways, where it names them. */
  originRunway?: string;
  destinationRunway?: string;
  /** The plan's route in Navigraph Charts. */
  charts?: string;
  /** SimBrief's own PDF of this plan. */
  ofp?: string;
}

export interface PlanRead {
  state: 'idle' | 'checking' | 'failed';
  message: string | null;
  at: string | null;
  /** What is known about the plan the aircraft gets. Left out while there is nothing to say. */
  status?: { state: 'current' | 'otherFlight' | 'any2GsxOther' | 'cantTell'; line: string };
  latest: { requestId: string; madeAt: string; from: string; to: string; verdict: 'tonights' | 'differs' | 'notTonights' | 'notAirline' | 'cantTell' | 'cancelled' | 'another' } | null;
}

export type SessionState = 'checking' | 'signedIn' | 'signedOut' | 'cantTell';

/** A site the pilot signs in at, by the key its plugin declares. */
export type SessionSite = string;

export type AskId = 'startRest' | 'startActiveSky' | 'startMsfs' | 'startVpilot' | 'startPegasusApp' | 'jumpseat' | 'makePlan' | 'submitFiling' | 'refreshPegasus' | 'loadAtOrigin' | 'startPegasus' | 'connect' | 'completePegasus' | 'disconnect';

export interface PlanAsk {
  id: AskId;
  state: 'waiting' | 'current' | 'seen' | 'done' | 'skipped';
  kind: 'seen' | 'done';
  title: string;
  line: string;
  raisedAt: string;
  closedAt: string | null;
  fact: string | null;
  /** Done may be pressed: every ask of kind done, and every Pegasus ask. */
  canDone: boolean;
  /** wayPoint is about to connect or disconnect vPilot: the ask has one button, Stop. */
  countdown?: { round: number; secondsLeft: number };
  /** On the connect ask, only while another pilot is online with the callsign: whether "Connect anyway" may be pressed. */
  anyway?: boolean;
  /** The line is wayPoint's own about vPilot, shown in place of the usual one. */
  said?: boolean;
  /** Off blocks and Pegasus is still to be started. */
  amber: boolean;
  /** The booking ask while wayPoint books in its own window; `working` on the connect ask while wayPoint is at it. Left out when the switch is off. */
  window?: 'working' | 'waiting' | 'stopped' | 'booked' | 'limited';
  /** One value is not the same on the page as in the flight: both sides, with the words around them. */
  differs?: { said: string; then: string; here: DifferenceSide; there: DifferenceSide };
  /** On the filing ask: wayPoint files by itself from then on. On the booking ask: the site has a fault, and wayPoint looks for the booking again then. */
  until?: string;
  /** The pilot's press was answered without the new plan: it may be pressed again. Left out when false. */
  stalled?: boolean;
  /** An older plan the last press found: taken only with "Use this plan". */
  offers?: { requestId: string; from: string; to: string; madeAt: string };
  /** The one filled button, named by what it does in wayPoint's window. Left out when the thing to do now is not there. */
  open?: string;
  /** A booking is there or may be on its way: the ask does not say to press. Left out when false. */
  mayBeBooked?: boolean;
  /** A press may have booked and has no answer, so wayPoint only looks. `of` says whose it is: this flight's, an earlier flight's, or `note`
   * where wayPoint can't read whether there is one. `at` goes back with "No booking there", which may be said while `mayEnd` is true. */
  openPress?: { of: 'flight' | 'earlier' | 'note'; button: string; at: string | null; mayEnd: boolean };
  /** On the booking ask, where coming back to wayPoint looks for the booking. `why`: what the latest look said: `ready`, no booking for this flight; `none`, the site is at another airline. `unsure`: one with the flight's airports is there, and it may be from before the flight. */
  back?: { looks: boolean; since: string | null; why: ListsAt | null; byHand: boolean; unsure?: boolean };
  /** Booked, and the plan did not come by itself: the press that reads it is the one to make now. Left out when false. */
  reads?: boolean;
  /** The plan may be filed already: the ask does not offer to file it again. Left out when false. */
  mayBeFiled?: boolean;
  /** A booking that failed may be tried again: wayPoint looks first, then books. On the filing ask: its window works again later. On the connect ask: vPilot refused, and wayPoint asks it once more. */
  canRetry?: boolean;
  /** "Start the rest" covers this start ask, which stands behind it. Left out when false. */
  inRest?: boolean;
  /** Where the core stands with what it does for this ask: its own state by its name, since when, and in seconds the core's own limit for
   * that state. Left out on a closed ask and where wayPoint does nothing. */
  activity?: { at: string; since: string; slowAfter?: number; /** At noticesFirst: how many; absent when not known. */ notices?: number };
}

export interface DifferenceSide { name: string; value: string | null }

export interface Check {
  id: 'tonights' | 'filing' | 'atOrigin' | 'aircraft' | 'callsign';
  state: 'waiting' | 'matches' | 'differs' | 'cantTell';
  note: string;
  distanceNm: number | null;
}

export interface LoadItem { state: 'absent' | 'notYet' | 'unavailable' | 'called' | 'running' | 'done' | 'cantTell'; words: string }

export interface Loading {
  boarding: LoadItem;
  refuel: LoadItem;
  boarded: number | null;
  paxPlanned: number | null;
  fuelPlanKg: number | null;
  any2Gsx: { answering: boolean; phase: string | null } | null;
  /** The loading app gets the aircraft ready and has not begun to load it. */
  preparing?: true;
  /** What the handling says of its pushback; absent for any other state. */
  pushback?: 'called' | 'running';
  /** The sim's fuel, only once a GSX refuel proved it rising; null: can't tell. */
  fuelNowKg: number | null;
  /** GSX's cargo, 1 to 100 while boarding runs, 100 once done; null: can't tell. */
  cargoPercent: number | null;
}

export interface UpcomingFix { ident: string; distanceNm: number; minutes: number | null; altitudeFt: number | null }

export interface RoutePlace {
  next: { ident: string; distanceNm: number; minutes: number | null } | null;
  lastIdent: string | null;
  toGoNm: number;
  toGoMinutes: number | null;
  landingAbout: string | null;
  todNm: number | null;
  todMinutes: number | null;
  todAbout: string | null;
  tocNm: number | null;
  tocMinutes: number | null;
  tocAbout: string | null;
  plannedLevelFt: number | null;
  planFuelHereKg: number | null;
  upcoming: UpcomingFix[];
}

export interface DebriefPlan {
  times: PlanTimes;
  durations: { taxiOutMin: number | null; airMin: number | null; taxiInMin: number | null; blockMin: number | null };
  initialAltitudeFt: number | null;
  callsign: string | null;
  fuel: { blockKg: number | null; /** The trip fuel the plan states. */ burnKg: number | null; landingKg: number | null; /** The plan was made in pounds. */ converted: boolean };
  fixes: PlanFix[];
  /** The plan's own runways, where it names them. */
  originRunway?: string;
  destinationRunway?: string;
}

/** What SimBrief can be given as the type of an aircraft (GET /api/simbrief/profiles). */
export interface ProfileChoice { id: string; name: string }
export interface ProfilesView {
  /** cantRead: SimBrief's list is not there, and only its default is sure. */
  state: 'ready' | 'cantRead';
  listed: ProfileChoice[];
  /** The pilot's own saved airframes of this type. */
  saved: ProfileChoice[];
  /** What was sent last for this aircraft, 'default' among it. */
  remembered: string | null;
  /** When SimBrief gave its list. */
  readAt?: string | null;
  /** With cantRead: why wayPoint may not ask now, and for how long. */
  limit?: string | null; limitSeconds?: number | null;
}

export interface SetupTool { id: string; found: boolean; ticked: boolean }

export type PluginState = 'on' | 'off' | 'notFound' | 'notSetUp' | 'signInNeeded' | 'failed' | 'notUsed';
/** A route a control posts to: `field` names its value in the body, `with` what the body holds besides. */
export interface PluginRoute { route: string; field?: string; with?: Record<string, string> }
/** One setting of a plugin, as declared, with what is set (WayPoint.Core/Plugins/PluginCatalogue.cs). What its kind has no use for is left out. */
export interface PluginSetting {
  key: string;
  /** Switch, number, choice, account, secret, signIn or info; a later core may know more. */
  kind: string;
  label: string; help?: string;
  /** For a secret "set" or "not set", never the secret. */
  value?: string | number | boolean;
  /** A secret's last four, where wayPoint may show them. */
  ending?: string;
  min?: number; max?: number; choices?: { value: string; label: string }[];
  session?: SessionState; words?: string; link?: string;
  save?: PluginRoute; remove?: PluginRoute;
  /** Whether this page may change it from where it is. Absent where there is nothing to change. */
  canChange?: boolean;
}
export interface Plugin {
  id: string; name: string;
  /** All four null for one whose own description could not be used. */
  group: string | null; icon: string | null; tint: string | null; benefit: string | null;
  /** The plugin's own version, and that of the program on the PC, each a short text to draw as text; absent where none was given. */
  version?: string; programVersion?: string;
  state: PluginState; reason: string | null;
  /** Whether the pilot uses this program; absent where there is no such tick. */
  ticked?: boolean;
  /** A file of the pilot's own; absent for all that is built in. */
  yours?: boolean;
  /** While it is off: what the pilot goes without, in one line. */
  whenOff?: string;
  /** True while a switch of the pilot's keeps it out, whatever the state says; absent while it is on. */
  isOff?: boolean;
  /** What switches it on and off, where this page may; else absent. A program has its tick instead. */
  use?: PluginRoute;
  settings?: PluginSetting[];
}
/** How one plugin stands with the pilot's switches (WayPoint.Core/Setup/ProgramList.cs). */
export interface PluginUse {
  id: string; on: boolean; reason?: string; line?: string;
  /** A program that is off by its missing tick alone: wayPoint doesn't start it. A network's client can still be connected once it runs. */
  unticked?: boolean;
}
/** "Where do I find it?" of one plugin: text, and a link that may lead to its own hosts only. */
export interface CatalogueHelp { steps: string[]; cant: string; link?: string; words?: string; hosts?: string[] }
/** What the page draws every tool from (WayPoint.Core/Plugins/CataloguePage.cs). All of it is text. */
export interface CataloguePage {
  about: { id: string; role?: string; called?: string; help?: CatalogueHelp }[];
  tiles: { id: string; name: string; icon: string; tint: string }[];
  scenarios: { id: string; tools: string[]; airline?: string; planner?: string; network?: string; asks: Record<string, string> }[];
  asks: Record<string, string>;
  /** Keys that are saved while their plugin can't be used, each with the press that takes it away. */
  kept?: { id: string; name: string; label: string; remove: PluginRoute; canChange: boolean }[];
}
/** GET /api/plugins; `page` where it was asked for. */
export interface PluginCatalogue { plugins: Plugin[]; page?: CataloguePage }

export interface SetupBrief {
  stored: boolean;
  scenarios: string[];
  featured: string | null;
  featuredAt: string | null;
  simbrief: 'saved' | 'skipped' | 'none';
  vatsim: 'saved' | 'skipped' | 'none';
  airline: 'saved' | 'skipped' | 'none';
  tools: SetupTool[];
  /** wayPoint makes the SimBrief plan in its own window. Left out when off. */
  makePlan?: boolean;
  /** The pilot chose SimBrief's page in their own browser. Left out when off. */
  simBriefInBrowser?: boolean;
  /** wayPoint books in its own window. Left out when off. */
  bookForMe?: boolean;
  /** wayPoint files the plan in its own window. Left out when off. */
  fileForMe?: boolean;
  /** wayPoint connects and disconnects vPilot. Left out when off. */
  connectForMe?: boolean;
  /** wayPoint presses in Pegasus. Left out when off. */
  handlePegasus?: boolean;
  /** wayPoint starts the pilot's apps after Dispatch. Left out when off. */
  startTools?: boolean;
  /** wayPoint also closes apps that run as administrator, once Windows has asked. Left out when off. */
  closeAdministrators?: boolean;
  /** The Charts button is shown. Left out when off. */
  chartsButton?: boolean;
  /** The briefs as figures. Left out for lines. */
  briefFigures?: boolean;
}

/** Only the first run and Connections are sent this: it carries the identifier. */
export type WallpaperTint = 'theme' | 'blue' | 'green' | 'amber' | 'violet';

/** The picture to draw now; `own` is one of the pilot's own, fetched with the token. */
export interface Wallpaper { id: string; own: boolean; strength: number; tint: WallpaperTint; showAircraft: boolean }

/** One line of a flow, in the order wayPoint works (WayPoint.Core/Setup/FlowLines.cs). */
export interface FlowLine {
  id: string;
  name: string;
  does: string;
  byWayPoint: boolean;
  state: 'found' | 'missing' | 'account' | 'notSetUp';
  control: { kind: 'switch' | 'swap' | 'account'; on: boolean; enabled: boolean } | null;
  group: string | null;
  /** Its side of MSFS in the start order; `sim` is MSFS itself, null a line that is not in the order. */
  place?: 'before' | 'sim' | 'after' | null;
  /** Its plugin is missing, was refused or failed. A program that is only not found is not that. */
  pluginOut?: boolean;
  /** What went wrong in its plugin, in the words of the Plugins section. */
  trouble?: string;
}

/** The airline's lists as last read (WayPoint.Core/Booking/AirlineLists.cs). */
export type ListsAt = 'none' | 'reading' | 'ready' | 'signedOut' | 'chooseAirline' | 'robotCheck' | 'unreadable' | 'noAnswer' | 'noWindow' | 'limited' | 'notInUse' | 'noticesFirst' | 'siteDown';
export interface FlightRow {
  to: string; from: string | null; callsign: string | null; operator: string | null; types: string[];
  departs: string | null; arrives: string | null; duration: string | null; days: string | null;
  today: boolean | null; scheduledAt: string | null;
}
export interface FleetRow { registration: string; typeName: string | null; bookedByAnother: boolean }
/** The flight's booking, looked at once more as its tracker starts (WayPoint.Core/Session/FlightSession.Standing.cs). `from`, `to`: of another booking, where they are not the flight's; without them `sameAirports`, or they were not read. */
export interface BookingStanding {
  at: 'reading' | 'stands' | 'gone' | 'changed' | 'notKnown'; why?: ListsAt | null; readAt?: string | null; from?: string | null; to?: string | null; otherNumber: boolean; sameAirports: boolean;
  /** The pilot is asked, and the tracker waits for the answer. */
  asks: boolean;
  /** "Fly this booking" was pressed, and the look before it runs. */
  looks: boolean;
  presses: ('bookAgain' | 'flyBooking' | 'goOn')[];
}
export interface FleetView {
  flight: { to: string; callsign: string | null; departs: string | null };
  at: ListsAt; readAt: string | null; from: string | null; aircraft: FleetRow[];
  figures: { passengers: string | null; level: string | null; alternate: string | null } | null;
}
/** One of the pilot's airlines on vAMSYS's airline page: its id there, name and code. `current` is the one vAMSYS has active. */
export interface AirlineChoice { id: string; name: string; prefix: string; current: boolean }
/** Why the airline page could not be read: then there is no list, never a part of one. */
export type AirlinesWhy = 'noCards' | 'badCard' | 'noPick' | 'notShown';
export type AirlineSwitchAt = 'working' | 'done' | 'already' | 'bookingOpen' | 'bookingUnknown' | 'notListed' | 'unreadable' | 'notConfirmed'
  | 'signedOut' | 'chooseInWindow' | 'noAnswer' | 'notPressed';
/**
 * The airline the pilot flies for, as vAMSYS showed it; `name` null is "can't tell". `list` absent: the airlines can't be told,
 * `why` says why when it is known. `switch`: the last switch, through the reading that follows it. `changed`: the airline was
 * changed in vAMSYS itself while it was read.
 */
export interface AirlineIdentity {
  name: string | null; from: 'select' | 'operator' | null; choices: number | null;
  list?: AirlineChoice[]; why?: AirlinesWhy; switch?: { at: AirlineSwitchAt; name: string | null; /** Notices stood before the list: nobody looked for an open booking. */ bookingNotLooked?: true; /** With it: the airline left; absent when not known. */ left?: string }; changed?: boolean;
}
export interface AirlineLists {
  airline?: AirlineIdentity;
  /** With `limited`: what to say, with the time vAMSYS may be read again. */
  limit?: string | null;
  /** With noticesFirst: how many the airline wants read before its site goes on; absent when not known. */
  notices?: number;
  /** With notInUse: the airline's plugin does not work, and why. */
  off?: string | null;
  /** Kept from before, and not read since: these flights are offered, and nothing is said of one that is not among them, nor of where the pilot is. */
  kept?: boolean;
  /** With it: whose flights they are. It is no word on the airline the pilot has now. */
  keptAirline?: string;
  version: string; at: ListsAt; readAt: string | null; from: string | null; cut: boolean; flights: FlightRow[]; fleet: FleetView | null;
  /** A booking is open in vAMSYS: its route when known, and where the flights listed now leave from. The name is vAMSYS's text. */
  open?: { from: string | null; to: string | null; listName: string | null; listCode: string | null };
}

/** The jumpseat in vAMSYS (WayPoint.Core/Booking/JumpseatSteps.cs). */
export type JumpseatAt = 'working' | 'signedOut' | 'chooseAirline' | 'robotCheck' | 'reading' | 'noAnswer' | 'done' | 'notDone' | 'refused'
  | 'unknown' | 'noAirport' | 'alreadyThere' | 'notOffered' | 'several' | 'bookingOpen' | 'noButton' | 'unknownPage' | 'notPressed' | 'notLoaded' | 'notSaved'
  | 'limited' | 'noWindow' | 'otherAirline' | 'openedAnew' | 'elsewhere' | 'noticesFirst';
/** `says` is the limit's words, where vAMSYS has the pilot or vAMSYS's own message: text only. Before `until` wayPoint's own limit lets none out. */
export interface JumpseatView { at: JumpseatAt; icao: string; says?: string; until?: string; /** At noticesFirst: how many; absent when not known. */ notices?: number }

export interface Airframe { id: string; name: string; registration: string | null; aircraftType: string | null }

/** The real flight of the booked route (WayPoint.Core/Session/RealViews.cs). Dates are "yyyy-MM-dd". */
export interface Twin {
  source: 'fr24' | 'adsblol';
  outcome: 'found' | 'route' | 'none' | 'cantTell';
  why?: string | null;
  number?: string | null;
  type?: string | null;
  day?: string | null;
  plannedDay?: string | null;
  offAt?: string | null;
  seenLive: boolean;
  attribution?: string | null;
}

export interface RealSummary {
  takeOffAt: string | null; landedAt: string | null; runwayOff: string | null; runwayOn: string | null; distanceNm: number | null; airMinutes: number | null;
}

export interface DistancePoint { alongNm: number; altitudeFt: number | null }

/** The debrief's part on the real flight. `profile` is present only while the raw track is kept. */
export interface RealDebrief {
  source: 'fr24' | 'adsblol';
  outcome: 'found' | 'route' | 'none';
  number?: string | null;
  type?: string | null;
  day?: string | null;
  summary?: RealSummary | null;
  compare: { state: 'available' | 'done' | 'noTrack' | 'cantTell'; credits: number };
  lines: { topic: string; words: string }[];
  profile?: { flown: DistancePoint[]; plan: DistancePoint[]; real: DistancePoint[] } | null;
  attribution?: string | null;
}

/** The Flightradar24 account (WayPoint.App/RealWorldService.cs). The token is never here, only its last four. */
export interface RealAccount {
  hasKey: boolean; last4: string | null; ceiling: number; monthUsed: number | null; left: number | null;
  fr24Last30Days: number | null; usageReadAt: string | null; source: 'fr24' | 'adsblol';
}

/** MSFS in front and a card can be shown: there, else in Windows; or always one of them, or both. */
export type NotifyWhere = 'automatic' | 'windows' | 'sim' | 'both';

export interface SetupView extends SetupBrief {
  /** The Flightradar24 account; absent where nothing reports it. */
  realWorld?: RealAccount;
  /** The lines of each scenario's flow. */
  flows?: Record<string, FlowLine[]>;
  /** The programs start in the order wayPoint suggests. */
  suggestedOrder?: boolean;
  /** "Wallpaper": the choice as saved, and the pilot's own pictures, oldest first. */
  wallpaper: { picture: string | null; strength: number; tint: WallpaperTint; plainInFlight: boolean; showAircraft: boolean; own: string[]; panelOpacity: number; showTips: boolean; reduceMotion: boolean };
  notifications: { needsYou: boolean; countdown: boolean; flightDone: boolean; /** Absent from a core before 1.0.1: on. */ updates?: boolean;
    /** Absent from a core before 1.0.6: on. */ atcAhead?: boolean; atcOnline?: boolean; atcMessages?: boolean; offVatsim?: boolean; away?: boolean;
    /** Absent from a core before 1.0.14: on. */ wrongAltimeter?: boolean; /** Windows' sound with them. Absent from a core before 1.0.15: on. */ sound?: boolean;
    /** Absent from a core before 1.0.16: on. */ landing?: boolean; topOfDescent?: boolean; arrivalChanged?: boolean; standReady?: boolean;
    pilotMessages?: boolean; /** Absent from an older core: on. */
    /** Where they appear. Absent from a core before 1.0.16: 'automatic'. */ where?: NotifyWhere };
  /** Which settings these are: every setup post sends it back. */
  version: string;
  /** False while no tools have been saved: the found ones are then shown ticked. */
  toolsChosen: boolean;
  detected: { id: string; found: boolean; via: string | null }[];
  finishedLater: boolean;
  identifier: string | null;
  vatsimId: string | null;
  /** "Connect vPilot for me", and where wayPoint's plugin stands. */
  vPilot: { on: boolean; state: 'ready' | 'nextStart' | 'waits' | 'leftOut' | 'notFound' | 'foreign' | 'failed'; /** vPilot still runs the plugin of an earlier wayPoint. */ older?: boolean };
  /** The saved airline site's address. */
  airlineSite: string | null;
  proof: { from: string; to: string; madeAt: string } | null;
  proofProblem: string | null;
  /** "Close my apps when MSFS closes": a tick for each found and ticked tool. */
  closing: { on: boolean; tools: { id: string; close: boolean }[] };
  /** "Start my apps and MSFS": a tick for each found and ticked program wayPoint can start. */
  starting: { on: boolean; tools: { id: string; start: boolean }[] };
  /** "wayPoint handles Pegasus". `asks`: the buttons it doesn't know yet, so it asks the pilot for those. */
  pegasus: { on: boolean; submit: boolean; asks: ('refresh' | 'start' | 'continue' | 'next')[] };
  /** "Keep wayPoint on top": wayPoint's own window stays over other programs. "Keep the PC awake during a flight". "Close to the tray", absent from a core before 1.0.15: on. "Start with Windows", absent from one: off. */
  window: { onTop: boolean; keepAwake: boolean; closeToTray?: boolean; startWithWindows?: boolean };
  /** "Tell me about newer versions of my apps". `made`: the day of the list, absent while there is none; `tooOld`: it says nothing any more; `projects`: GitHub is asked about at least one project the pilot named, absent when not. Absent from a core before 1.0.16: on. */
  appVersions?: { on: boolean; made?: string; tooOld?: boolean; projects?: boolean };
  /** What wayPoint calls the pilot, null for nothing. Only wayPoint's own window on the PC gets it: for a phone, the tablet and a browser there is no such field. */
  callMe?: string | null;
  /** "Your apps". */
  apps?: AppsView;
}

export type AppMoment = 'withWayPoint' | 'onStart' | 'beforeSim' | 'simRuns';

/** One app of "Your apps"; `tool` marks one of the five wayPoint starts and closes by its own rules. */
export interface AppRow {
  id: string; name: string; tool: boolean; on: boolean; moment: AppMoment; close: boolean;
  state: 'missing' | 'startedBySim' | 'running' | 'notRunning' | 'cantTell';
  /** It runs, and is seen to run as administrator. Absent when not. */
  administrator?: boolean;
  /** The start options, empty for none; only for an app the pilot added, on the PC. */
  options?: string;
  /** The project on GitHub as owner/name, empty for none; only for an app the pilot added, on the PC. */
  project?: string;
  /** The versions of that project can't be compared with the program's; only on the PC. Absent when not, and while nothing is said. */
  unmatched?: boolean;
  /** The installed version as it is shown; absent when it was not read, or not looked at yet. */
  version?: string;
  /** Absent while nothing is said: before the first look, while a flight is open, and with the switch off. */
  verdict?: 'newer' | 'leftOut' | 'same' | 'cantTell';
  /** Only with `newer` and `leftOut`. */
  newest?: string;
  /** wayPoint can compare this app's version, and has looked for it. Absent when not. */
  listed?: boolean;
  /** With `cantTell`: it could be compared, but its installed version was not read or is none wayPoint knows. Absent when not. */
  unread?: boolean;
  /** What the app does by itself about a newer version, where its maker says so. */
  saysItself?: 'asksAtStart' | 'showsIt';
  /** The maker's page; only on the PC. */
  page?: string;
}

/** The apps with a newer version. `flows`: by scenario, the ids of its flow in its order, with or without a newer version. */
export interface AppUpdates {
  /** `told`: the pilot said "Not now" to this version. */
  apps: { id: string; name: string; installed: string; newest: string; told: boolean }[];
  flows: Record<string, string[]>;
}

/** `canChange` is false away from the PC. */
export interface AppsView {
  scanned: boolean; canChange: boolean; simListReadable: boolean;
  groups: { id: string; title: string; apps: AppRow[] }[];
}

/** A switch that a damaged settings file has left off: its name, and where it stands. */
export interface LeftOff { name: string; section: string; plugin?: string; /** In Flows: which switch. */ row?: string }
/** A changed file to ask about, or a start that failed. */
export interface AppNotice {
  key: string; id: string; name: string; kind: 'changed' | 'failed';
  why?: 'needsAdmin' | 'missing' | 'refused' | 'cantTell' | 'badOptions' | null;
}

export interface Atis {
  state: 'online' | 'none' | 'cantTell';
  letter: string | null;
  landing: string[];
  departure: string[];
  readAt: string | null;
}

export interface AirportNetwork {
  icao: string;
  atis: Atis;
  /** Null when it can't be told. */
  online: { name: string; frequency: string }[] | null;
  plannedRunway: string | null;
  sameAsPlan: boolean | null;
}

/** One weather report in fields (WayPoint.Core/Weather/WeatherReport.cs). Null or empty: not in it, or not readable. */
export interface WeatherReport {
  windFromDeg: number | null; windVariable: boolean; windKt: number | null; gustKt: number | null;
  /** The two directions the wind swings between. */
  swingFromDeg: number | null; swingToDeg: number | null;
  visibilityM: number | null; visibilityOrMore: boolean;
  /** "NE", where the report gives the visibility to one side only. */
  visibilitySide: string | null;
  /** Beside the prevailing one; the side is "NE", null where none is named. */
  lowestM: number | null; lowestSide: string | null;
  runwayVisibility: { runway: string; metres: number; toMetres: number | null; bound: 'more' | 'less' | null; tendency: 'rising' | 'falling' | 'steady' | null }[];
  /** "-SHRA", "BR", "TS". */
  weather: string[];
  /** The report says that no weather matters. */
  noWeather: boolean;
  /** Codes of what has passed. */
  recent: string[];
  clouds: { cover: string; baseFt: number | null; kind: string | null }[];
  noClouds: boolean;
  temperatureC: number | null; dewPointC: number | null; qnhHpa: number | null; qnhInHg: number | null;
  /** Runways; or all of them. */
  windShear: string[]; windShearAll: boolean;
  /** The report expects no change that matters. */
  noChange: boolean;
  trend: WeatherTrend[];
  automatic: boolean; corrected: boolean; special: boolean; hasRemarks: boolean;
  approaches: string[]; transitionLevel: number | null;
  /** What was not measured of a part that was read. */
  missing: ('sides' | 'temperature' | 'dewPoint' | 'cloudKind')[];
  /** Parts the station held with slashes: it did not measure them. Text only. */
  notGiven: string[];
  /** What could not be read, in the report's own words: text only. */
  unread: string[];
  moreUnread: boolean;
}

/** A part of what a report expects next. The times are "10:30", UTC; its report has no trend of its own. */
export interface WeatherTrend {
  kind: 'tempo' | 'becoming' | 'chance'; chance: number | null;
  from: string | null; until: string | null; at: string | null; report: WeatherReport;
}

/** The report chosen for an airport (WayPoint.Core/Weather/AirportWeather.cs). `source` null: none, and `why` says what was looked for. */
export interface AirportWeather {
  icao: string; source: 'atis' | 'activeSky' | 'sim' | null; letter: string | null; was: string | null;
  at: string | null; readAt: string | null; report: WeatherReport | null;
  /** No source gives a newer one: it is the last that was read. */
  old?: boolean;
  /** The report's original words: text only. */
  text: string | null; why: string | null;
  differs: { windFromDeg: number | null; windKt: number | null; qnhHpa: number | null } | null;
  /** The wind's part across the runway, and of its gusts, as the arrival's brief says it; left out where there is none to tell. */
  acrossKt?: number; acrossGustKt?: number; acrossSide?: 'left' | 'right';
  /** The local time ahead of UTC, in minutes: now, and at the arrival what is in force at the landing until that is over. Left out where it isn't certain. */
  zone?: number;
  /** What the forecast has for the landing. Only at the arrival, until the landing. */
  atLanding?: LandingForecast;
}

/** WayPoint.Core/Weather/AirportWeather.cs. */
export interface LandingForecast {
  /** The landing time it was asked for, in whole minutes. */
  for: string;
  /** The forecast's own time, null when it gives none, and when wayPoint read it. */
  issuedAt: string | null; readAt: string;
  storms: 'expected' | 'atTimes' | 'possible' | 'none';
  /** With storms, their own rain and gusts. */
  rain: 'light' | 'moderate' | 'heavy' | null;
  gustKt: number | null;
  /** How sure each of them is, in the words of `storms`. Null without it. */
  rainHow: 'expected' | 'atTimes' | 'possible' | null; gustHow: 'expected' | 'atTimes' | 'possible' | null;
  /** Of what lasts then: FEW, SCT, BKN, OVC, VV, or "none" where no cloud matters. Null: not told. */
  cloudCover: string | null;
  /** The lowest broken or overcast base; null with less. */
  cloudBaseFt: number | null;
}

/** What VATSIM's public data says about this flight. The pilot's ID is never in it. */
export interface Network {
  state: 'online' | 'notConnected' | 'unknown';
  why: string | null;
  readAt: string | null;
  callsign: string | null;
  filing: {
    state: 'none' | 'seen' | 'skipped';
    canOpen: boolean;
    reading: boolean;
    filedAt: string | null;
    seenAt: string | null;
    callsign: string | null;
    differences: { field: string; filed: string; planned: string }[];
    same: boolean;
    /** The values to file by hand, while wayPoint's own filing has stopped. */
    copy?: { name: string; value: string }[];
    /** False on an airline flight whose booking has no button that files the plan. */
    onBooking?: false;
  };
  connect: { callsign: string | null; type: string | null };
  squawk: { assigned: string | null; sent: string | null } | null;
  departure: AirportNetwork;
  arrival: AirportNetwork | null;
  briefing: boolean;
  /** VATSIM says the pilot is online now: their flight can be opened on VATSIM Radar. */
  canTrack?: boolean;
}

export interface ToolState { id: string; state: 'running' | 'notRunning' | 'cantTell' | 'planRead' | 'noPlan' | 'starting' | 'waiting' | 'wasRunning' | 'didntStart' | 'withSim' }

/** One program of the run of starting. */
export interface StartingTool {
  id: string; state: 'waiting' | 'starting' | 'running' | 'wasRunning' | 'withSim' | 'didntStart' | 'cantTell' | 'left'; why: string | null;
  /** An app's own name; null or left out for a tool the page names itself. */
  name?: string | null;
  /** It starts once MSFS is ready. */
  afterSim?: boolean;
  /** An app with start options: it may have done its work and ended. */
  hasOptions?: boolean;
}
/** `live`: something is still to be started or waited for. `coversSim`: the run speaks for the sim. */
export interface Starting {
  live: boolean; coversSim: boolean; tools: StartingTool[];
  /** Nothing is started until the flight's booking, plan and filing are seen; `heldFor` is the one it waits for now. */
  held?: boolean; heldFor?: 'booking' | 'plan' | 'filing' | null;
  /** The pilot left that step out: only their word starts the run. */
  skipped?: boolean;
  /** MSFS, for the programs that start after it: waited for, not ready in its time, or closed. */
  sim?: 'waiting' | 'notReady' | 'closed' | null;
  /** The first program that waits for MSFS. */
  next?: string | null;
  /** How many of the programs that should run were seen running, and how many should: not those switched off or closed by the pilot. */
  up: number;
  of: number;
  /** The ids that should run, don't, and that wayPoint is not at. */
  missing: string[];
  /** "Start the rest" can be pressed. */
  canRest: boolean;
  /** How many the pilot closed the ask of, and how many are switched off in Flows. */
  closed: number;
  leftOut: number;
}

/** One passed-on value: a value with where it came from, or why there is none. */
/** Something the pilot is told once (WayPoint.Core/Session/FlightAlerts.cs). */
export interface FlightAlert {
  id: string; kind: 'atcMessage' | 'offVatsim' | 'wrongAltimeter' | 'away' | 'atcAhead' | 'atcOnline'
    | 'landing' | 'topOfDescent' | 'arrivalChanged' | 'standReady' | 'pilotMessage' | 'needsYou'; title: string; body: string; at: string;
}

/** The altimeter setting and what is to be set instead (WayPoint.Core/Sim/AltimeterRule.cs). */
export interface AltimeterSetting {
  hpa: number; kind: 'std' | 'qnh' | 'qfe' | 'other';
  wrong: 'setStandard' | 'setQnh' | null;
  /** What the nearer airport reports; in inches of mercury too where it reports those. */
  qnhHpa: number | null; qnhInHg: number | null;
}

/** The part of the ground the aircraft is in and what tells it (WayPoint.Core/Stages/GroundPart.cs). `since` is null when its beginning was not seen. */
export interface GroundPart { part: 'pushback' | 'taxiOut' | 'rollOut' | 'taxiIn' | 'linedUp' | 'takeOffRoll'; since: string | null; from: 'handling' | 'movement'; /** In the taxi to the runway, how much of the way to where the take-off begins is behind, 0 to 1; absent where nothing tells it. */ way?: number; /** The runway the take-off begins on, as the sim names it; absent while it is not near, not read or not sure. */ runway?: string }

/** Where on an airport the aircraft is (WayPoint.Core/Session/Snapshot.cs). `none`: on nothing the airport has. The name is the sim's own, null when it has none. */
export interface AirportPlace { kind: 'none' | 'stand' | 'taxiway' | 'runway'; name: string | null; airport: string | null }

/** The place a stage began at: the stand left (taxiOut), returned to (prepare) or parked on (onStand), or the runway of the take-off (climb), with when the roll began, or of the landing (taxiIn). `airport`: null where it is not known. */
export interface KeptPlace { stage: 'prepare' | 'taxiOut' | 'climb' | 'taxiIn' | 'onStand'; at: string | null; name: string; airport: string | null; rollBegan: string | null }

/** One station online here or on the rest of the route; no distance where the aircraft is likely in it. */
export interface AtcRow { callsign: string; name: string | null; frequency: string; distanceNm: number | null; minutes: number | null; atArrival: boolean }

/**
 * A stretch of the route ahead, in nm from the aircraft; only ever likely (WayPoint.Core/Network/AtcSpans.cs). `noneSeen` is
 * given only where the core knows the area and nobody was online in it by the last feed (`network.readAt`); every doubt is
 * `unknown`. Those of stations may overlap.
 */
export interface AtcSpan {
  kind: 'station' | 'noneSeen' | 'unknown'; fromNm: number; toNm: number;
  /** The aircraft itself is likely in it, not only the route beside it. */
  here: boolean;
  /** Of a station, as `name` and `frequency`. */
  callsign: string | null; name: string | null; frequency: string | null;
}

/** The ATC around and ahead (WayPoint.Core/Network/AtcAhead.cs). */
export interface AtcAhead {
  state: 'ok' | 'none' | 'cantTell'; why: string | null; hereKnown: boolean; here: AtcRow[]; next: AtcRow[]; nearUnplaced: string[];
  /** In the order the aircraft meets them; empty when `state` is cantTell. */
  spans: AtcSpan[];
}

export interface AwayAtc { callsign: string; frequency: string }

/** Where a time away from VATSIM stands (AwayView in WayPoint.Core/Session/FlightSession.Away.cs). */
export interface AwayView {
  step: 'askLeave' | 'leaving' | 'leaveByHand' | 'away' | 'checking' | 'taken' | 'connectedAs' | 'coordinate' | 'observer' | 'cantTellAtc' | 'filingFirst' | 'planNotFiled' | 'connecting' | 'connectByHand'
    | 'lookingForPlan' | 'planUnread' | 'planWaits' | 'planChanged' | 'planGone' | 'planByHand' | 'filing' | 'filingUnknown' | 'back';
  since: string; offline: boolean; callsign: string; type: string | null;
  here: AwayAtc | null; online: AwayAtc[] | null; observer: string | null; squawk: string | null;
  /** The plan as it reads now, or read at the press, beside the other one. */
  mine: string | null; theirs: string | null;
  line: string | null; button: string | null; fileByHand: boolean; notSaved: boolean;
  /** The pilot files it themselves in this return. */
  byHand: boolean;
  /** The connection ended without wayPoint's doing. */
  unasked?: boolean;
  /** The pilot stays off it. */
  quiet?: boolean;
  /** Nothing can be asked of vPilot, and why. */
  noPlugin?: boolean; why?: string | null;
  /** It ended while wayPoint was closed, or the sim was. */
  sinceUnknown?: boolean;
  /** The plan from before is the filing, not what the connection showed. */
  seenFiled?: boolean;
  /** What becomes of a plan that is not there: of Reconnect, and while it is looked for only `files`. `first`: filed before the connect. */
  ifGone?: 'first' | 'files' | 'asks' | 'filed' | 'byHand' | null;
  /** Back, with the plan wayPoint filed on this return attached; before the connect, the plan is in the network's list. */
  filed?: boolean;
  /** Back, with a plan on the pilot's own connection. */
  attached?: boolean;
  /** Null while connected, and when neither the top of descent nor the ATC ahead is known. */
  backBy?: AwayBackBy | null;
}

/** By when the pilot is needed again (WayPoint.Core/NetworkClient/AwayBackBy.cs). An estimate, at the speed of now. */
export interface AwayBackBy {
  /** Which of the two comes first; the present moment when the pilot is needed already. */
  about: string; by: 'topOfDescent' | 'atc';
  /** Along the plan route, from the aircraft. */
  nm: number;
  /** Not all before it is known: the pilot can be needed earlier. */
  mayBeEarlier: boolean;
}

/** A stretch flown off VATSIM (WayPoint.Core/NetworkClient/AwayStretch.cs). A share is of the plan route, 0 to 1; null when the aircraft could not be placed. */
export interface AwayStretch {
  from: string;
  /** Null when neither the return nor the end of the flight was seen. */
  to: string | null;
  fromShare: number | null; toShare: number | null;
  /** It began before `from`, while wayPoint was closed, or the sim was. */
  sinceUnknown: boolean;
}

/** One message of a controller (WayPoint.Core/NetworkClient/AtcMessages.cs). */
export interface AtcMessage { n: number; kind: 'private' | 'radio' | 'selcal'; from: string; frequency?: string; at: string; text?: string }

export interface FlightValue { value: string | null; source: 'pilot' | 'sim' | 'booking' | 'plan' | 'soonest' | null; reason: string | null }

export interface FlightValues {
  departure: FlightValue; destination: FlightValue; aircraftType: FlightValue; registration: FlightValue; airline: FlightValue;
  flightNumber: FlightValue; callsign: FlightValue; departureTime: FlightValue; network: FlightValue;
}

/** One aircraft Start offers. typeFrom is found (the sim or a file said it), remembered (the pilot picked it once) or null. */
export interface OfferedAircraft {
  registration: string; aircraftType: string | null; typeFrom: 'found' | 'remembered' | null; source: 'sim' | 'livery' | 'last';
  livery?: string | null; airline?: string | null;
  /** The ICAO code of the livery's own airline; left out where it can't be told. */
  airlineCode?: string;
  /** The airlines it was flown for before, from the logbook's callsigns. */
  flownFor?: string[];
}

/** What was typed for a cancelled flight. The aircraft fields are null after a free flight. */
export interface KeptStart {
  scenario: ScenarioId; from: string; to: string | null; registration: string | null; aircraftType: string | null;
  callsign: string | null;
  /** HH:mm, UTC. */
  departureTime: string | null;
  /** The row of the airline's list. */
  row?: { to: string; callsign: string | null; departs: string | null } | null;
  /** The SimBrief plan already made that was used. */
  planId?: string | null;
  airframe?: string | null;
  /** The booking of that flight, still open at the airline, and whether its plan is there. */
  booked?: { from: string; to: string; plan: boolean };
}

/** What the Start screen offers; absent while a flight is open. */
export interface StartOffer {
  kept?: KeptStart | null;
  /** The registration of the last flight. */
  lastFlown?: string | null;
  /** The pilot's saved SimBrief airframes; left out where none was read. */
  airframes?: Airframe[];
  /** The airport wayPoint would fill in as From; null when it knows none. */
  from?: { icao: string; source: 'sim' | 'lastFlight' } | null;
  /** Every airport near the aircraft standing in the running sim, by code; from is one of them only when it is alone. */
  near?: string[];
  scan: 'looking' | 'read' | 'notFound' | 'cantTell';
  aircraft: OfferedAircraft[];
  /** The SimBrief types wayPoint can list. */
  types: string[];
  /** Types the pilot picked once, by registration. */
  rememberedTypes: Record<string, string>;
  callsign: string | null;
  /** UTC. */
  departureTime: string;
  /** Routes flown before, from the logbook; the From wayPoint suggests first. */
  flown?: FlownRoute[];
  /** The pilot's latest SimBrief plan, already made; null when none was read. */
  plan?: MadePlan | null;
  /** What became of the press that looks for that plan; left out before one. */
  /** `readAt`: when SimBrief last gave a plan, which stays while it is looked at again. */
  planLook?: { state: 'checking' | 'found' | 'failed'; message: string | null; readAt?: string | null };
}

/** `last` is "yyyy-MM-dd". */
export interface FlownRoute { from: string; to: string; times: number; last: string; blockMinutes: number | null }

export interface MadePlan {
  /** SimBrief's id of it: what Start names to use this very plan. */
  id: string;
  from: string; to: string; madeAt: string; callsign: string | null; aircraftIcao: string | null; registration: string | null;
  departs: string | null; blockMinutes: number | null;
}

/** What wayPoint knows of a newer one. `ahead`: this one is newer than the published; `ready`: fetched, and a flight came between. */
export interface UpdateView {
  state: 'none' | 'latest' | 'ahead' | 'newer' | 'installing' | 'ready';
  version: string | null; build: number | null;
  /** The same version as this one, built again. */
  newBuild: boolean;
  /** wayPoint can put it in by itself; else the pilot gets Setup.exe. */
  inApp: boolean;
  /** Not closed with Later. */
  prompt: boolean;
  failed: boolean;
  checkedAt: string | null; couldNotCheck: boolean;
}

export interface BackupNotice {
  state: 'failed' | 'damaged' | 'replacing' | 'stuck' | 'beside';
  /** Of a failed one. */
  why?: 'noRoom' | 'notWhole' | 'cantWrite' | null;
  /** The flight a failed one was made after; '' when that can't be told. */
  flight?: string | null;
  /** When the backup on offer was made, and how many flights it holds. */
  at?: string | null; flights?: number | null;
  /** Of stuck, and of beside (a new file was started, a damaged one is still there): the name the pilot's own file has now. */
  file?: string | null;
}

export type FoundCase =
  | 'endNotOver' | 'endInTracker' | 'tracked' | 'staysBooked' | 'routeUnread' | 'flown' | 'planProven' | 'planAsked' | 'planMissing' | 'planUnread'
  | 'signedOut' | 'unread';
export type FoundPress =
  | 'flyBooking' | 'itsPlan' | 'notItsPlan' | 'anotherFlight' | 'openBookings' | 'lookAgain' | 'goOn' | 'signIn' | 'withoutAirline' | 'answerEnd' | 'endAsItIs';
export type FoundPlace = 'airline' | 'tracker' | 'planner';
export type FoundPlaceAt = 'waiting' | 'reading' | 'read' | 'notRead';
/** `again`: from when wayPoint may look there again. `why`: where the airline's reading stands, when it is not read. */
export interface FoundPlaceView { place: FoundPlace; at: FoundPlaceAt; why?: ListsAt; readAt?: string; again?: string }
/** One thing that was found, with its one filled press and its links. The first is the question; the others are lines under it. */
export interface FoundRow {
  case: FoundCase; main: FoundPress | null; links: FoundPress[];
  from?: string; to?: string;
  /** The planner's latest plan: the booking's own, the one asked about, or another flight's, by the case. */
  plan?: { id: string; from: string; to: string; madeAt: string };
  readAt?: string;
  /** When that booking was flown. */
  flownAt?: string;
  /** The flight whose end is not over. */
  flight?: string;
  again?: string;
}
/** What wayPoint looked at before a flight of the airline. Without `until` a look that goes on waits for the pilot. */
export interface Found {
  places: FoundPlaceView[]; rows: FoundRow[]; since?: string; until?: string;
  /** A flight waits for the look and starts by itself when nothing stands against it. */
  starts: boolean;
  /** The way to fly that was asked for, while a press still waits for the look or for the pilot's answer. */
  scenario?: ScenarioId;
  /** "Go on" is taken now. */
  goesOn?: boolean;
  /** No booking is open, read then. */
  noBooking?: string;
}

/** The one flight to fill in next: a booking, the way back, or after a diversion on to the planned airport. `why` only with "none". */
export interface Suggestion {
  kind: 'none' | 'booking' | 'wayBack' | 'plannedAirport'; from: string | null; to: string | null;
  why: 'reading' | 'noFlight' | 'placeUnknown' | 'noWayBack' | 'bookingElsewhere' | 'bookingUnread' | 'otherPlan' | null;
  /** "otherPlan" also while a look goes on. "notOpen" alone says that no booking is open. */
  bookings: 'notKnown' | 'notOpen' | 'one' | 'moreMayBeOpen';
  /** How the last flight was flown; all null with a booking. `airline` is the code of its callsign. */
  scenario: ScenarioId | null; airline: string | null; registration: string | null; aircraftType: string | null;
}

export type StepId =
  | 'look' | 'book' | 'plan' | 'file' | 'appsHeld' | 'program' | 'simReady' | 'trackerRefresh' | 'trackerStart' | 'connect' | 'recording' | 'endQuestion'
  | 'trackerComplete' | 'report' | 'disconnect' | 'closePrograms';
export type EndWhy =
  | 'returned' | 'diverted' | 'awayFromAirport' | 'landingUnseen' | 'trackedBefore' | 'slewedDown' | 'slewed' | 'leftElsewhere' | 'landedElsewhereFirst'
  | 'interrupted' | 'froze' | 'trackedLate' | 'trackerGone' | 'placeNotKnown';

export interface EndQuestion {
  why: EndWhy;
  /** False: there is no report to send, and "End this flight" is the answer. */
  asksReport: boolean;
  /** "Later" was pressed: it is folded. It stands in full again after a restart. */
  later: boolean;
  /** Set: "Send it" was the answer, and the report is still to be sent. */
  sendItAt?: string;
  /** Codes of the airports; without `landed` wayPoint doesn't know where. */
  landed?: string;
  planned?: string;
  /** What the tracker and the network's client are called. */
  tracker?: string;
  client?: string;
  /** Left out where wayPoint doesn't know. */
  connected?: boolean;
  canDisconnect: boolean;
  /** Minutes are set for the disconnect after parking: it may come before the answer. */
  disconnectsFirst?: boolean;
  /** What became of "Disconnect now" where the client did not disconnect. */
  disconnectSaid?: string;
}

export type StepAt =
  | 'working' | 'waiting' | 'tryingAgain' | 'needsYou' | 'skipped' | 'doneByHand' | 'done';
export type StepOn =
  | 'signIn' | 'airlineChoice' | 'securityCheck' | 'notices' | 'siteLimit' | 'booking' | 'plan' | 'filing' | 'feed' | 'disconnect' | 'earlierProgram' | 'sim'
  | 'simGone' | 'screen' | 'tracker' | 'trackerBooking' | 'report' | 'flightEnd' | 'yourAnswer';
export type StepWhy =
  | 'notBegun' | 'yours' | 'youStopped' | 'youLeftOut' | 'stepLeftOut' | 'switchedOff' | 'signInExpired' | 'otherBookingOpen' | 'alreadyBooked'
  | 'otherAirline' | 'otherSite' | 'notListed' | 'severalListed' | 'listUnread' | 'noAircraft' | 'severalAircraft' | 'dayUnclear' | 'differs'
  | 'fieldMissing' | 'notReady' | 'refused' | 'noButton' | 'buttonOff' | 'pageChanged' | 'pageError' | 'noAnswer' | 'windowClosed' | 'noWindow'
  | 'notFound' | 'flightChanged' | 'planChanged' | 'otherFiling' | 'noFilingText' | 'notConfirmed' | 'notPressed' | 'pressUnknown'
  | 'notSaved' | 'notSeen' | 'noFile' | 'needsAdmin' | 'badOptions' | 'fileChanged' | 'gone' | 'interrupted' | 'tooLate' | 'cantSee' | 'leftOpen'
  | 'simNotReady' | 'simClosed' | 'flightReplaced' | 'restarted' | 'moved' | 'flightNotFinished' | 'flightUnknown' | 'notAsPlanned'
  | 'trackerStopped' | 'callsignTaken' | 'connectedAlready' | 'notConnected' | 'stillConnected';
export type StepOut =
  | 'lookAgain' | 'goOn' | 'didItMyself' | 'notThere' | 'notThisTime' | 'signIn' | 'makeAgain' | 'readAgain' | 'fileMyself' | 'skipFiling' | 'startWithout'
  | 'startNow' | 'startedIt' | 'startAppsNow' | 'keepWaiting' | 'openTracker' | 'startMyself' | 'goOnWithoutTracker' | 'connectNow' | 'connected' | 'flyOffline'
  | 'crashed' | 'resume' | 'endFlight' | 'sendAsItIs' | 'noReport' | 'later' | 'itsSent' | 'doIt' | 'leaveIt';

/** Where one step of the flight stands. `once`: it can't be undone, and is pressed once. */
export interface StepState {
  step: StepId;
  state: StepAt;
  since: string;
  /** The presses that lead on. */
  outs: StepOut[];
  once: boolean;
  /** Which program, by its id: only with step 'program'. */
  program?: string;
  on?: StepOn;
  why?: StepWhy;
  /** When this state ends by itself; absent when it does not, or when that is not known. */
  until?: string;
  /** While trying again: when, which try it will be, and of how many. */
  nextTry?: string;
  try?: number;
  tries?: number;
}

export interface Snapshot {
  now: string;
  /** Until "It's sent", of the newest flight finished without its report: whose report was not seen as sent; '' when the callsign is unknown. */
  unsentReport?: string;
  /** That flight, for "It's sent". */
  unsentReportFlight?: string;
  /** The tracker of that flight, by its id, while it can be opened; absent when it is unknown or not in use. */
  unsentReportTracker?: string;
  /** That flight did not end at its planned airport, so its report is the pilot's. */
  unsentReportElsewhere?: boolean;
  /** How many such flights there are; absent below two. */
  unsentReportCount?: number;
  /** When the newest of several ended; absent when unknown. */
  unsentReportAt?: string;
  /** `goes`: wayPoint pressed Submit a moment ago. `maybe`: what came of it is not known. `notSent`: it stopped before Submit. */
  unsentReportStands?: 'goes' | 'maybe' | 'notSent';
  /** After "Fly on from here" could not disconnect vPilot: the callsign it is still connected as. */
  stillConnected?: string;
  /** The disconnect after parking: `at` while its warning stands, `doneAt` once it was made. `flightId` goes with its presses. */
  parkedDisconnect?: { flightId: string; client: string; callsign: string; since?: string; at?: string; doneAt?: string };
  /** Whether a newer wayPoint is out; absent where no updater runs. */
  update?: UpdateView;
  /** No flight is open any more, and what ends the last one still runs; absent otherwise. */
  finishing?: boolean;
  /** Newer versions of the pilot's apps; absent when there is none, and while a flight is open. */
  appUpdates?: AppUpdates;
  /** A backup that failed, or one to put in the place of a damaged flights file; absent when there is nothing to say. */
  backup?: BackupNotice;
  /** wayPoint crashed last time and the pilot has not answered yet; absent when not. */
  crashedLastTime?: boolean;
  /** Which wayPoint of this PC acts; none where this one is alone. */
  hand?: 'other' | 'taken' | 'takenInFlight';
  /** Absent while a flight is open or not put away yet. */
  suggestion?: Suggestion;
  source: 'real' | 'replay';
  sim: { state: 'off' | 'running' | 'paused' | 'noData'; name: string | null; since: string; lastSampleAt: string | null; flightLoaded: boolean; mainMenu: boolean; lastName: string | null;
    /** MSFS's program runs and has not let wayPoint in yet. Left out when false. */
    loading?: boolean };
  stage: { id: StageId | null; since: string | null; reason: 'simOff' | 'noFlight' | 'notRecording' | 'ambiguous' | null };
  flight: null | {
    id: string;
    status: 'open' | 'interrupted' | 'completed' | 'incomplete';
    startedAt: string;
    endedAt: string | null;
    stages: { id: StageId; at: string | null; repeat: boolean }[];
    interruption: Interruption | null;
    figures: Figures;
    profile: Profile;
    active: boolean;
    /** The pilot may cancel it: it has not left the blocks. */
    canCancel?: boolean;
    /** Absent until it was looked at again, and once the pilot has answered. */
    bookingStanding?: BookingStanding;
    /** The plan that was filed is no longer on the network, and the pilot is asked; without "fileAgain" wayPoint may not file it. */
    planGone?: { presses: ('fileAgain' | 'fileMyself' | 'goOn')[] };
    /** Dispatched and not off blocks: at the stand, MSFS went, a restart found it gone, or found the flight long past its time. "Stop for tonight" is offered. */
    atGate?: 'stands' | 'simGone' | 'allGone' | 'longAgo';
    /** A critical phase of an active flight: the core raises nothing that can wait. */
    quiet?: boolean;
    /** Parked elsewhere than planned: the line that says so. The flight goes on until the pilot ends it. */
    staysOpen?: string;
    /** The question at the end of a flight. While it is there nothing is sent, closed or disconnected by wayPoint itself. */
    endQuestion?: EndQuestion;
    /** When wayPoint started again in the middle of this flight's end, which goes on. */
    startedAgainAt?: string;
    /** Nothing of it is open any more: wayPoint put it away, and its page stays until the pilot flies on or the next flight begins. */
    allOver?: boolean;
    /** The flight is over, and its report is still open. */
    endOpen?: boolean;
    /** What is to be told now, the first first. */
    alerts?: FlightAlert[];
    /** What controllers sent the pilot, the newest first. */
    messages?: AtcMessage[];
    /** Only on a flight flown on VATSIM. */
    atc?: AtcAhead;
    /** In cruise and connected: "Step away" shows. */
    canStepAway?: boolean;
    away?: AwayView;
    /** The stretches of this flight off the network so far, the open one too. */
    aways?: AwayStretch[];
    /** When the connection to VATSIM ended in flight without wayPoint's doing, while it lasts. */
    offSince?: string;
    /** Absent while the setting is not read or not seen to follow the aircraft: the page says "not read", and nothing is wrong. */
    altimeter?: AltimeterSetting;
    /** Absent while wayPoint doesn't know, at the stand, in the air and from an older core. */
    ground?: GroundPart;
    /** The last take-off rejected in this taxi out: when its roll began and when it was slow again. */
    rejected?: { began: string | null; ended: string | null };
    /** When each take-off of the flight was rejected, oldest first. */
    rejections?: string[];
    /** When it climbed again out of each approach, oldest first; null where that was not seen. */
    goArounds?: (string | null)[];
    /** It is quiet as the minutes after a rejected take-off still run. */
    afterRejected?: true;
    /** While an emergency is on. `none`: why no airport is told. */
    emergency?: Emergency;
    /** It is quiet as the minutes after an emergency still run. */
    afterEmergency?: true;
    /** Absent while it is not read. */
    airportPlace?: AirportPlace;
    /** Far from the booked destination and not coming nearer: no time ahead is told. */
    notHeadingThere?: true;
    /** Absent while there is nothing to ask, low, and in the quiet. */
    goingAsk?: GoingAsk;
    /** MSFS runs and nothing is read of it since then: whether it crashed. */
    hungAsk?: { since: string };
    /** The tracker stopped running in flight; `since` is the first look that missed it. */
    trackerGone?: { since: string };
    /** Once the pilot said it the arrival's weather, runway, ATC and estimate are this airport's; the plan stays the booked one. */
    goingTo?: GoingTo;
    /** The places that were read, in the order they came. */
    keptPlaces?: KeptPlace[];
    start: Start | null;
    /** Done was pressed. */
    closed: boolean;
    /** "Fly on from here" also disconnects this flight's callsign from VATSIM. */
    disconnectsOnNext?: boolean;
    /** The Pegasus report of a finished flight, while it was not seen as sent. `canSend`: wayPoint presses it, or would on
     *  "Send it". `mayBeSent`: whether it went through can't be seen. `afterRestart`: nothing is pressed before "Send it".
     *  `held`: the core's sentence on why it sends nothing of a flight that did not end as planned. `sends`: wayPoint was told to
     *  send it and is at it, or waits for what `waitsFor` says; without it nothing goes before a press. */
    report?: { canSend: boolean; mayBeSent: boolean; afterRestart: boolean; held?: string; sends?: 'works' | 'waits'; waitsFor?: string };
    staticId?: string | null;
    /** What Open SimBrief passes on, slot by slot. */
    values?: FlightValues;
    plan?: Plan | null;
    planRead?: PlanRead | null;
    place?: RoutePlace | { cantTell: string } | null;
    asks?: PlanAsk[];
    /** Said where "Every step is done." would stand, while Pegasus's log shows no tracking. */
    pegasusNotStarted?: string;
    checks?: Check[];
    loading?: Loading | null;
    /** The tools of this flight's flow, in flow order. */
    flow?: string[];
    /** Only on an open flight whose programs wayPoint starts. */
    starting?: Starting;
    /** Only on a flight of an online scenario. */
    network?: Network | null;
    /** The weather at both ends, while the flight is open and the airports are known. */
    weather?: { departure: AirportWeather; arrival: AirportWeather | null } | null;
    sector?: SectorWeather | null;
    brief?: Brief | null;
    warning?: WarningAhead | null;
    /** The real flight of the booked route; absent until one was looked for. */
    /** The SimBrief profile chosen on Fly; left out with SimBrief's default. */
    simBriefProfile?: string;
    twin?: Twin;
  };
  /** `pitchDeg`: nose up is positive. `simTime`: the date and time in the sim, UTC, for the light only; while its clock stands or the sim is gone it goes on from the last reading. Both are null until read. `slew`: true, and only there while slew is on. `simRate`: only there while it is not 1. */
  values: Record<string, Value>;
  recorder: { state: 'idle' | 'recording' | 'waiting' | 'failed'; lastSavedAt: string | null; problem: string | null };
  /** At most three; null when the file can't be read. */
  recent: RecentFlight[] | null;
  setup: SetupBrief;
  /** The ticked tools only. */
  tools: ToolState[];
  /** Left out while none is chosen, and while plain in flight applies. */
  wallpaper?: Wallpaper;
  /** Panel solidity, Show tips and Reduce movement; left out while all are at their defaults. */
  look?: { panelOpacity: number; showTips: boolean; reduceMotion: boolean };
  offer?: StartOffer;
  /** Says when the airline's lists changed: the page fetches them then. */
  lists?: { version: string; at: string | null; airline?: AirlineIdentity };
  /** Where the airline has the pilot, and when its page said so. Missing while it was never read. */
  airlineAirport?: { icao: string; at: string };
  /** The jumpseat at work, or what the last one did. Missing while there is nothing to say. */
  jumpseat?: JumpseatView;
  /** What is said about closing the tools after MSFS closed. */
  closing?: ClosingView;
  /** Set while wayPoint counts down to a press in Pegasus. */
  pegasus?: PegasusCountdown;
  /** Whether the pilot is signed in, per site; a site nothing is known of is left out. */
  sessions?: Partial<Record<SessionSite, SessionState>>;
  /** Whether wayPoint may use each plugin: `reason` says why one that is switched on can't work, `line` what is gone while it is off. */
  plugins?: PluginUse[];
  /** By way to fly, the plugins a flight of it needs that are off; absent while none is. */
  needs?: Record<string, string[]>;
  /** What is said or asked about the pilot's apps, oldest first. */
  appNotices?: AppNotice[];
  /** Absent once the pilot has answered. None: nothing could be read of the file. */
  leftOff?: LeftOff[];
  /** What was found before a flight of the airline; absent while nothing was looked at. */
  found?: Found;
  /** Where each step of the flight stands, in the order of the evening, or of the look before one; absent without either. */
  steps?: StepState[];
}

export interface PegasusCountdown { flightId: string; step: 'continue' | 'refresh' | 'next' | 'start' | 'forward' | 'complete' | 'submit'; round: number; secondsLeft: number }

export type LeftOpen = 'notReported' | 'reportUnproven' | 'pegasusCantTell' | 'stillOpen' | 'noWindow' | 'asking' | 'otherPlace' | 'noPath'
  | 'cantRead' | 'refused' | 'cantTell' | 'declined' | 'noHelper';

export interface ClosingView {
  state: 'countdown' | 'held' | 'asks' | 'closing' | 'left' | 'flightCantTell';
  /** Beside `asks`: what "Stop for tonight" left, as far as it is known. */
  stays?: { booking: boolean; flightPlan: boolean; disconnects: boolean };
  /** Which exit of the sim: "Keep them open" sends it back. */
  round: number;
  secondsLeft: number | null;
  /** `name` is set for an app of the pilot's: the page has no table of those. */
  tools: { id: string; name?: string; state: 'closing' | 'waiting' | 'leftOpen'; why: LeftOpen | null; /** Left open, and seen to run as administrator. */ administrator?: true }[];
  /** In the countdown, and beside `asks`: the apps last seen to run as administrator. One that is not known is not in it. */
  administrator?: { id: string; name?: string }[];
}

// The Insights view (WayPoint.Core/Insights/InsightsView.cs). Dates are "yyyy-MM-dd", the PC's local ones.
export interface Band { from: number; to: number }
export interface Figure { value: number | null; counted: number; of: number }
export interface StableShare { stable: number; judged: number; cantTell: number }
export interface ScoreSummary { state: 'scored' | 'partsOnly' | 'none'; number: number | null }
export interface LeadFlight { date: string; from: string | null; to: string | null; rate: number | null; stable1000: boolean | null; g: number | null; word: LandingWord | null }
/** The first 10 flights that have the value against the last 10; `first10` is null below 20. */
export interface FormRow { last10: Figure; first10: number | null; told: number }
/** `touchdown`: the median G at touchdown; the aim is a G up to `touchdownTo`. The landing rate beside it is `you.rate`. */
export interface FormView { approach: FormRow; descent: FormRow; airTime: FormRow; pushback: FormRow; touchdown: FormRow; touchdownTo: number }
export interface WeekView { flights: number; ratesJudged: number; inBand: number; approachesJudged: number; stable: number; latest: LeadFlight | null }
export interface ScorePoint { id: string; date: string; landing: number | null; flight: number | null; median: number | null }
export interface TrendPoint { id: string; date: string; rate: number; inBand: boolean; median: number | null; latest: boolean; best: boolean; g: number | null; word: LandingWord | null }
/** `bestMixed`: the best score is of landings from before 1.0.16, whose place on the runway did not count, and later ones that count it. */
export interface TrendView { points: TrendPoint[]; of: number; bestMixed: boolean }
export interface StartCount { at: number; flights: number; imported: number; sets?: Sets<'flights'> | null }
export interface LandingSquare { date: string; high: boolean | null; low: boolean | null; latest: boolean }
export interface InsightMilestone {
  /** `bandStreak`: soft or good landings in a row. */
  kind: 'firstFlight' | 'firstLanding' | 'firstType' | 'bandStreak' | 'stableStreak' | 'flights' | 'hours' | 'bestScore';
  date: string; code: string | null; from: string | null; to: string | null; value: number | null; count: number | null; type: string | null;
}
/** The way from a count to its flights, by the count's name where it stands: `stable.judged` is the `judged` of its `stable`. `getFlightSet` takes it. A count without one has no way: it stays plain text. */
export type Sets<Count extends string> = { [Name in Count]?: string };
export interface TypeCard {
  key: string; name: string | null; flights: number; firstFlown: string; lastFlown: string; blockMinutes: Figure; rate: Figure;
  stable: StableShare; fuelReason: Reason; rates: { rate: number; inBand: boolean }[];
  airframes: { registration: string | null; flights: number; blockMinutes: Figure; rate: Figure; lastFlown: string; sets?: Sets<'flights'> | null }[];
  trend: TrendView;
  /** The median G, each landing with a G (oldest first, also one without a rate), and the limit of the type. */
  g: Figure; landings: { g: number; word: LandingWord }[]; limit: LandingLimit;
  sets?: Sets<'flights' | 'stable.stable' | 'stable.judged'> | null;
}
export interface AirportStats {
  code: string; visits: number; flights: number; firstVisit: string | null; rate: Figure; stable: StableShare;
  taxiIn: Figure; taxiOut: Figure; log: { date: string; in: number | null; out: number | null }[];
  /** Imported sessions whose filing names it: no visit and no figure comes from them. */
  imported: number;
  /** The median G at touchdown. */
  g: Figure;
  /** The runways landed on. Null without a landing, and while one of them is still to be worked out. */
  runways: RunwaysThere | null;
  /** The most wind across at a landing there. Null without a landing. */
  across: Most | null;
  sets?: Sets<'visits' | 'taxiOut.of' | 'runways.counted' | 'runways.of' | 'stable.stable' | 'stable.judged'> | null;
}
/** Landings by runway, the most landed on first. `counted`: landings whose runway is known. `sceneryBeside`: how far off its centreline a landing was can't be told; null while a landing that decides it is still to come. */
export interface RunwaysThere { runways: { runway: string; landings: number; sceneryBeside: boolean | null; sets?: Sets<'landings'> | null }[]; counted: number; of: number }
export interface RouteStats { a: string; b: string; flights: number; blockMinutes: Figure; againstPlan: Figure; weight: number; local: boolean; sets?: Sets<'flights'> | null }
export interface MapPlace { code: string; lat: number; lon: number; flights: number }
/** `step`: which of wayPoint's own steps it was, where the recording holds it; null for the other kinds. */
export interface Piece { kind: 'waypoint' | 'pilot' | 'tool' | 'services' | 'unknown'; from: number; to: number; step: 'book' | 'plan' | 'file' | null }
/** `middles`: of the steps of `account`. */
export interface Evening { id: string; date: string; start: string; pushback: string; minutes: number; pieces: Piece[]; newPlanAt: number[]; account: Account; middles: StepMiddle[] }
export interface CaughtItem { date: string; what: string; note: string | null; stillSo: boolean }
export interface LogRow {
  id: string; date: string; from: string | null; to: string | null; toReason: 'noAirport' | 'endedElsewhere' | 'notAsPlanned' | null;
  /** Left out where it ended as planned, and where nobody can say. */
  ended?: Ended;
  /** Where it landed, when `to` has none. Null: it can't be told. */
  landedAt: string | null;
  /** Where it was going, when it did not end there. */
  plannedTo: string | null;
  /** Minutes on stand against the plan, plus is late. Only with `tooFew` in `stoodOut`; null also when it can't be told. */
  atStand: number | null;
  aircraft: string | null; registration: string | null; callsign: string | null; blockMinutes: number | null; rate: number | null;
  landing: ScoreSummary; flight: ScoreSummary; stable1000: boolean | null; stable500: boolean | null;
  /** The G at touchdown and its word; both null without a reading, with the reason. */
  g: number | null; word: LandingWord | null; gReason: Reason | null;
  /** The measure that stood out; `nothing`: all that can be told were inside the usual; `tooFew` flights on the type before it; `waits`: something it rests on is still to come. */
  stoodOut: MeasureId | 'nothing' | 'tooFew' | 'waits';
  /** Each measure as it is shown, in the order of `Insights.measures`. Null: can't tell. */
  measures: (number | null)[];
  /** Its runway, its place on it or the wind across is still being worked out: a null of these is not known yet. */
  runwayToCome: boolean;
  /** "24L", and the wind across it in whole knots without its side. */
  runway: string | null; across: number | null;
  /** The two parts of that wind: plus from the left, plus from ahead. */
  windLeft: number | null; windAhead: number | null;
  /** Feet from the centreline, plus to the right. `exact`: the place is the sim's own; false is "about", null is no place. */
  side: number | null; exact: boolean | null;
}
/** The last approaches, newest first (`GET /api/insights/approaches`), of one type when it is asked for. `leftOut`: newer flights without an approach to draw. `unread`: flights still to be read, so there may be more; not sent when there is none. */
export interface ApproachesView { approaches: FlownApproach[]; leftOut: number; unread?: number; band?: BandOfApproaches | null }
/** Where the approaches of a longer range were, when one was asked for: `flights` of the range, `toGo` of them not read yet, and of each lane how many are in it. Feet over a 3 degree path, and knots over the own touchdown speed. */
export interface BandOfApproaches { range: '50' | 'all'; flights: number; toGo: number; height: BandLane; speed: BandLane }
export interface BandLane { approaches: number; points: BandPoint[] }
export interface BandPoint { nm: number; from: number | null; to: number | null }
export interface FlownApproach {
  id: string; date: string; from: string | null; to: string | null; aircraft: string | null; touchdownSpeedKt: number | null;
  stable1000: boolean | null; stable500: boolean | null; flapsReason: Reason | null; gearReason: Reason | null; points: ApproachPoint[];
}
export type GoalId = 'stable' | 'touchdown' | 'rate' | 'descent' | 'pushback' | 'threshold' | 'centreline';
export interface GoalChoice { id: GoalId; from: number | null; to: number | null }
/** The place of the last touchdown, beside a goal of the touchdown: feet past the threshold. `exact` 0: it is "about". */
export interface PlaceNote { kind: 'place'; topic: 'touchdownPlace'; values: { point: number; before: number; exact: number }; history: null; count: null; ofLast: null }
export interface GoalView extends GoalChoice { chosen: boolean; type: string | null; last: boolean[]; met: number; unjudged: number; try: Note | PlaceNote | null; /** A flight of the last five is still to come: none is counted. */ waits: boolean;
  /** The last 20 flights it is counted over, oldest first, and how often it was missed on them. Empty and null while one is still to come. */
  flights: { id: string; met: boolean | null }[]; misses: Misses | null;
  /** Since the pilot picked it, and in the 20 flights before that. Null for wayPoint's own pick. */
  since: SincePicked | null; sets?: Sets<'misses.missed' | 'misses.judged'> | null }
export interface Misses { missed: number; judged: number; unjudged: number }
export interface SincePicked { since: Misses; before: Misses; type: string | null; mixed: boolean; waits: boolean; enough: boolean; words: string; sets?: Sets<'since.missed' | 'since.judged' | 'before.missed' | 'before.judged'> | null }
export type MuteTopic = 'slowEarlier' | 'descentLate';
export interface Coaching {
  version: string; open: boolean; goals: GoalView[]; choices: GoalId[]; bands: Band[];
  muted: { topic: MuteTopic; until: string | null }[];
  /** Flights still to be read or worked out that wayPoint's own pick has to look at. Until it is 0 it picks no goal. */
  waiting: number;
  /** How often each goal on offer was missed in the last 20 flights on the type flown last (null: of all types). `misses` is null while one is still to come. */
  missed: { id: GoalId; from: number | null; to: number | null; type: string | null; misses: Misses | null; sets?: Sets<'misses.missed' | 'misses.judged'> | null }[];
}
/** `usual` is null with too few values before it; `outside` without a value or a usual. `before`: the values that count, oldest first. */
export type MeasureId = 'descent' | 'speed' | 'touchdown' | 'point' | 'centreline' | 'airTime' | 'pushback';
export interface Measure { id: MeasureId; value: number | null; before: number[]; usual: { from: number; to: number; inside: number; all: number } | null; outside: boolean | null; reason: Reason | null }
/** `onType`: flights on its type before it. `counted`: the measures that have a value and a usual. With `ready` false or `waits` true a null `stoodOut` says nothing yet. */
export interface UsualOfFlight { onType: number; ready: boolean; counted: number; stoodOut: MeasureId | null; measures: Measure[]; waits: boolean }
/** Whole minutes, longer than planned is plus; `inside` cuts the air into the wind, the rest and a pause, and `whole` says why it is not cut. */
export interface AccountPart { id: string; shown: number | null; reason: Reason | 'noEnd' | 'planReadLate' | 'planOfAnotherDay' | 'endedElsewhere' | 'noAirport' | null; took: number | null; inside: AccountPart[]; whole: Reason | 'goAround' | null }
/** The minutes between the plan and the stand in parts that add up to `atStand`, and those before off blocks in steps that add up to `evening`. */
export interface Account {
  parts: AccountPart[]; atStand: number | null; evening: number | null; steps: AccountPart[];
  services: { service: string; minutes: number | null; runs: number | null; whole: number; counted: boolean }[];
  largest: string | null; pushback: number | null; newPlanAt: number[]; servicesOverlap: boolean;
}
/** What the pilot's flights say of the one that is planned or booked. `lines` is all of it as it is said. */
export interface BeforeYouGo {
  from: string | null; to: string; type: string | null;
  been: { landings: number; starts: number; flights: number; mayHaveBeen: number; notRecorded: number; toCome: number; sessionsHere: number; sessionsUnknown: number; first: boolean };
  last: { id: string; date: string; type: string | null; runway: string | null; across: number | null; g: number | null; sure: boolean } | null;
  runways: RunwaysThere | null; taxiIn: Figure | null; taxiInPlan: number | null; stable: StableShare | null;
  airTime: { from: number; to: number; counted: number; of: number; type: string } | null;
  waiting: number; onlyRunways: boolean; lines: { id: string; on: string | null; words: string }[];
  sets?: Sets<'been.landings' | 'been.starts' | 'stable.stable' | 'stable.judged'> | null;
}
/** Up to three ideas from where the pilot stands. `words` says each as it is said. */
export interface FlyNext {
  stand: { code: string | null; fromSim: boolean; reason: 'noFlight' | 'reading' | 'endUnknown' | 'notKnown' | 'simUnsure' | null; on: string | null; words: string };
  offers: {
    kind: 'way' | 'place' | 'type'; from: string; to: string; on: string; airMinutes: number | null; landings: number; type: string | null; routeOn: string | null;
    of: number; asLong: number; unknown: number; unreadable: number; leftOut: boolean; bySession: boolean; words: string;
  }[];
  toCome: number;
}
/** Two groups side by side. `enough`: both have the flights for it, and none is still to come. */
export interface Pair {
  first: { id: string; count: number; met: number | null; middle: number | null }; second: { id: string; count: number; met: number | null; middle: number | null };
  waits: boolean; difference: 'there' | 'mayBeChance' | 'not' | null; enough: boolean;
  sets?: Sets<'first.count' | 'first.met' | 'second.count' | 'second.met'> | null;
}
export interface AnswerFigure { value: number | null; count: number; of: number; toGo: number }
export interface WeatherCounts { told: number; came: number; didNotCome: number; cantTell: number; noneTold: number; cameNotTold: number; noneToldCantTell: number; notKnown: number }
/** What each question's answer holds: `Insights/Answers.cs`. */
export interface AnswerValues {
  landing: { g: number; word: LandingWord | null };
  runway: { point: AnswerFigure; centreline: AnswerFigure; about: boolean; sceneryBeside: boolean };
  stable: { stable: number; out: string[]; notAt500: number; known500: number; goneAround: number; knownGoAround: number };
  descent: { minutes: number | null; within: number | null; late: number | null; early: number | null; level: AnswerFigure };
  wind: { centreline: Pair };
  night: { touchdown: Pair; centreline: Pair; difference: Pair['difference'] };
  plan: { minutes: number | null; within: number | null; wind: { minutes: number | null; within: number | null; told: number | null; met: number | null; count: number; of: number; toGo: number } };
  told: { storm: WeatherCounts; rough: WeatherCounts };
  route: { departure: string; arrival: string; times: number | null; minutes: number | null; from: number | null; to: number | null; before: number };
  fuel: never;
  evening: { step: string; minutes: number; evening: number; middle: number | null; middleOf: number | null };
  atc: { of100: number };
}
export type QuestionId = keyof AnswerValues;
/** `need`: it waits for so many flights to be flown; `toGo`: for so many still to be read. `alone`: it is that of `flight` alone. `changes`: the newest first. */
export interface AnswerOf<Id extends QuestionId> {
  id: Id; group: 'flying' | 'plan' | 'evening'; state: 'answered' | 'waiting' | 'cantTell'; type: string | null; count: number; of: number;
  changes: { measure: string; over: boolean; count: number; gaps: boolean; since: string; sinceOn: string; new: boolean }[]; sources: string[];
  alone: boolean; flight: string | null; need: number | null; toGo: number; reason: Reason | 'endedElsewhere' | 'noAirport' | null;
  values: AnswerValues[Id] | null; changed: boolean; changedOn: string | null;
  sets?: Sets<'count' | 'of' | 'values.stable' | 'values.notAt500' | 'values.goneAround' | 'values.within' | 'values.late' | 'values.early' | 'values.times'> | null;
}
export type Answer = { [Id in QuestionId]: AnswerOf<Id> }[QuestionId];

// The pages of an answer and of a flight: `Insights/AnswerPages.cs` and `Insights/FlightPage.cs`. Flights stand oldest first. A value that is null can't be told, or is still to come.
export interface PageFlight { id: string; date: string; from: string | null; to: string | null }
/** `across`: whole knots, plus from the left. `middle`: of the ten up to it, null under 5. */
export interface TouchdownOn extends PageFlight { g: number; word: LandingWord | null; rate: number | null; across: number | null; middle: number | null }
/** `point`: feet past the threshold. `side`: feet from the centreline, plus to the right. `exact` false: the place is "about". `ahead`: whole knots along the runway, plus from ahead. */
export interface PlaceOn extends PageFlight {
  runway: string | null; point: number | null; side: number | null; exact: boolean | null; g: number | null; word: LandingWord | null; across: number | null; ahead: number | null;
}
export interface GatesOn extends PageFlight { gates: Gate[]; goneAround: boolean | null }
/** `minutes`: against the plan, plus is late. `level`: minutes flown level on the way down. */
export interface DescentOn extends PageFlight { minutes: number | null; level: number | null; stable1000: boolean | null }
export interface NightOn extends PageFlight { night: boolean; g: number | null; word: LandingWord | null; rate: number | null; side: number | null; exact: boolean | null }
/** Minutes against the plan, plus is longer or later. `calm`: the air time with the wind taken out. */
export interface PlanOn extends PageFlight { air: number | null; calm: number | null; taxiOut: number | null; taxiIn: number | null; offBlocks: number | null; stand: number | null }
/** 1 for yes, 0 for no, or a figure. Null with a reason: can't tell; without one: still to come. */
export interface ToldSide { value: number | null; reason: Reason | null }
export interface WeatherSides { stormTold: ToldSide; stormMet: ToldSide; roughTold: ToldSide; roughMet: ToldSide }
export interface ToldOn extends PageFlight { weather: WeatherSides }
/** `wind`: knots along the way, plus is from behind. `descent` and `stand`: minutes against the plan, plus is late. */
export interface RouteOn extends PageFlight {
  air: number | null; airPlan: number | null; wind: number | null; descent: number | null; g: number | null; word: LandingWord | null; stand: number | null;
}
/** `middle`: of the five up to it. */
export interface EveningOn extends PageFlight { minutes: number; middle: number | null }
export interface AtcStretch { state: 'online' | 'noneSeen' | 'unknown'; from: string; to: string }
export interface AtcOn extends PageFlight { along: AtcStretch[] }
/** Online where the aircraft was: it says nothing of a contact. */
export interface PositionOn { kind: 'centre' | 'approach' | 'tower'; callsign: string | null; name: string | null; from: string; to: string }
/** A step of the evening over the `of` evenings before on which it is known; `middle` is null under 8. */
export interface StepMiddle { id: string; middle: number | null; of: number }

/** Every landing on the type with a G; with a range asked for, those of the range. `usual`: the newest flight's G. `toGo`: flights still to be worked out for it. */
export interface LandingPage { landings: TouchdownOn[]; usual: Measure | null; form: FormRow; toGo: number }
/** The last 20 with a place. `beyond`: more than 2,500 ft past the threshold; it and the two sides are null under 10. */
export interface RunwayPage { landings: PlaceOn[]; beyond: number | null; beyondOf: number; left: number | null; right: number | null; sideOf: number }
/** `form` is of the type; its last ten are null under 5 that can be told. */
export interface StablePage { flights: GatesOn[]; descent: Pair; form: FormRow }
/** `minutes` of a flight is not rounded: it lies where it is judged. */
export interface DescentPage { flights: DescentOn[]; stable: Pair; form: FormRow }
/** The last 60 with a wind. `touchdown`: the G of the two groups; its difference is never said. */
export interface WindPage { landings: PlaceOn[]; touchdown: Pair }
export interface NightPage { landings: NightOn[] }
/** `form`: minutes the air time was off the plan, either way; its first ten are null under 60 flights on the type. */
export interface PlanPage { flights: PlanOn[]; air: AnswerFigure; taxiOut: AnswerFigure; taxiIn: AnswerFigure; offBlocks: AnswerFigure; stand: AnswerFigure; form: FormRow }
/** `newest`: the flight whose wind is drawn; its two lines are in its own page. `flights`: those of the last `of` with a storm or rough air, told or met. */
export interface ToldPage { newest: string; flights: ToldOn[]; of: number }
export interface RoutePage { flights: RouteOn[] }
export interface EveningPage { account: Account; steps: StepMiddle[]; evenings: EveningOn[] }
/** `positions`: of the newest flight alone. */
export interface AtcPage { flights: AtcOn[]; positions: PositionOn[] }
export interface AnswerPages {
  landing: LandingPage; runway: RunwayPage; stable: StablePage; descent: DescentPage; wind: WindPage; night: NightPage; plan: PlanPage; told: ToldPage; route: RoutePage;
  fuel: never; evening: EveningPage; atc: AtcPage;
}
/** `GET /api/insights/answer/{id}`: `answer` is as in `Insights.answers`. `page` is null while there is no answer; that of `stable` is there also while it waits or can't be told. */
export interface AnswerPageOf<Id extends QuestionId> { answer: AnswerOf<Id>; page: AnswerPages[Id] | null; /** Only when something was asked for beside the question. */ asked?: Asked | null }
/** The newest flights on the type that are counted. */
export type AnswerRange = '20' | '50' | 'all';
/** What the flights are split by: the key of a set. Wind across, airport landed at, start of descent, length, hour of Start, airframe, approach. */
export type SplitBy = 'wind' | 'to' | 'down' | 'len' | 'eve' | 'reg' | 'app';
/** A value of a set. Null: all other airports, and they have no way. `middle` of the stable ones is how many; it is null under 8 flights that can be told. `values`: each flight that can be told, oldest first, 1 for stable. */
export interface SplitGroup { id: string | null; count: number; middle: AnswerFigure; values: number[]; sets: Sets<'count'> | null }
/** The groups, `cantTell` and `toCome` add up to the flights in the range. `groups` null: under 10 of them, or the book is still being read. */
export interface Split { by: SplitBy; groups: SplitGroup[] | null; cantTell: number; toCome: number }
/** As the address has it: the core refuses what the question does not have. */
export interface AnswerAsk { type?: string; range?: string; split?: string }
/** `flights`: all on the type. `ranges` and `splits`: what this question offers with the flights there are. `range` null: it has none. */
export interface Asked { type: string | null; range: AnswerRange | null; flights: number; ranges: AnswerRange[]; splits: SplitBy[]; split: Split | null }
/** `GET /api/insights/answers?type=`: the rows of the first page, those that count inside one type for this one. */
export interface AnswersView { type: string | null; answers: Answer[]; goesWith: { pair: Pair; types: number; ofTypes: number; words: string } | null }
/** `POST /api/insights/answer/{id}/seen`: when it was opened last. */
export interface Seen { id: QuestionId; type: string | null; at: string }

/** `planned`: the runway of the plan. A reason stands where the value is null and is not still to come. */
export interface PlaceView {
  runway: string | null; planned: string | null; point: number | null; side: number | null; exact: boolean | null; across: number | null; ahead: number | null;
  pointReason: Reason | null; sideReason: Reason | null; acrossReason: Reason | null;
}
/** A point of the plan: knots along the way, plus is from behind. `at`: when it was passed. */
export interface WindPoint { ident: string; nm: number; toldKt: number | null; metKt: number | null; at: string | null }
/** `told` and `met`: the averages. `ofOneWay`: they are of the same way and may stand side by side. No points: `reason`. */
export interface WayWind { points: WindPoint[]; told: ToldSide; met: ToldSide; ofOneWay: boolean; reason: Reason | null }
export interface Gap { kind: 'away' | 'noContact' | 'paused'; stage: StageId | null; from: string; to: string }
/** `onlyLastAway`: there may have been other times away. */
export interface GapsView { all: Gap[]; minutes: number; onlyLastAway: boolean }
export interface ComparedValues { topic: string; yours: number | null; real: number | null; unit: string }
/** `compared` false: nothing was compared. `sentences`: lines that have no two values. */
export interface RealTable { number: string | null; type: string | null; compared: boolean; rows: ComparedValues[]; sentences: string[] }
/**
 * A taxi beside the earlier ones at its airport, over all aircraft, in whole minutes. `plan` null: the reason of the part in `Account` says why.
 * `middle`: null under 8 flights there before this one, and while one is still to come. `longest`: of the same flights, null under 2.
 */
export interface TaxiInside { airport: string | null; plan: number | null; middle: AnswerFigure; longest: number | null; sets: Sets<'middle.of'> | null }
/**
 * What is inside the parts of `Account`, beside its own `steps`, `services` and `pushback`. Only what was before the flight is counted.
 * `steps`: the middle of each over the last 20 evenings before, over all aircraft; empty without an evening. `toGo`: flights still to be read, until then no step has a middle.
 * `level`: minutes flown level on the way down. The wind told and met is in `FlightPage.wind`, the start of descent in `FlightPage.usual`.
 */
export interface InsideParts { steps: StepMiddle[]; toGo: number; taxiOut: TaxiInside; taxiIn: TaxiInside; level: ToldSide }
/** `to`: where it landed. `at`: when it started. */
export interface BesideFlight extends PageFlight { at: string }
/** Flights to put beside this one, on its type alone, older and later ones: the newest first, six of each at most. `sameLanding`: from another airport. */
export interface BesideFlights { sameRoute: BesideFlight[]; sameLanding: BesideFlight[] }
/** `minute`: to the landing, 0 there and minus before it. `feet`: above sea level, null can't tell. `gap`: no line joins it to the point before, for something between them was not recorded. */
export interface HeightPoint { minute: number; feet: number | null; gap: boolean }
/** The height from take-off to landing in 120 points at most, spread over the time that was recorded, the highest among them. No points: `reason`. */
export interface HeightLine { points: HeightPoint[]; reason: Reason | null }
/** `GET /api/insights/flight/{id}`: judged by the flights before it. `gaps` null: its recording can't be read. `before` and `after`: the ids of the flights beside it. */
export interface FlightPage {
  flight: LogRow; usual: UsualOfFlight; account: Account; landing: Score; score: Score; gates: Gate[]; place: PlaceView; weather: WeatherSides; wind: WayWind; gaps: GapsView | null;
  real: RealTable; before: string | null; after: string | null; inside: InsideParts; beside: BesideFlights; height: HeightLine; waits: boolean; unread: number;
}
/**
 * One minute of a flight. `minute` counts from `FlightMoments.from`. `phase` and `atc` say which of `FlightMoments.phases` and `.atc`, from 0, and stand without a sample too. The rest is of a sample, and null is "can't tell".
 * `height`: feet above sea level. `along` and `across`: the wind against the way flown, plus from behind and plus from the left; null where the way can't be told, on the stand say.
 * `plan`: the plan's wind along the way, null where it has none near.
 * `name`: the row is this moment itself. A minute between them has none, a moment that was not seen has no row, and an older core sends no names.
 */
export interface Moment {
  minute: number; phase: number; height: number | null; ground: boolean | null; speed: number | null;
  wind: number | null; along: number | null; across: number | null; plan: number | null; atc: number;
  name?: 'offBlocks' | 'takeOff' | 'touchdown' | 'onStand' | null;
}
/** `step`: only between Dispatch and off blocks. */
export interface MomentPhase { stage: StageId | null; step: 'waypoint' | 'tool' | 'services' | 'pilot' | 'unknown' | null }
/** `notKept`: offline, before off blocks, or from before 1.0.16. It is never "none seen", and neither is `unknown`, "can't tell". */
export interface AtcMoment { state: 'station' | 'noneSeen' | 'unknown' | 'notKept'; kind: 'centre' | 'approach' | 'tower' | null; callsign: string | null; name: string | null }
/** Minutes as in `Moment`, to a tenth. `gate`: 1,000 ft above the touchdown point. */
export interface MomentMarks { offBlocks: number | null; takeOff: number | null; descent: number | null; gate: number | null; touchdown: number | null; onBlocks: number | null }
/** Against the runway, with the signs of `Moment`. Null without a `reason`: still to come. */
export interface TouchdownWind { wind: number | null; along: number | null; across: number | null; reason: Reason | null }
export interface MinuteSpan { from: number; to: number }
/** `told`: 1 it was, 0 it came and was not told, null with a reason can't tell. */
export interface RoughMet { from: number; to: number; peakG: number; told: ToldSide }
/** `stretch`: where it was told. `told` and `came` as `WeatherSides` has them. */
export interface RoughMoments { stretch: MinuteSpan | null; told: ToldSide; came: ToldSide; met: RoughMet[] }
/**
 * `GET /api/insights/flight/{id}/moments`: from Dispatch, else off blocks, to the stand. A row every `every` minutes (1, or more on a flight too long for that) and the last one at `to`.
 * `reason`: why no row has a value of a sample.
 */
export interface FlightMoments {
  id: string; from: string; to: string; every: number; rows: Moment[]; phases: MomentPhase[]; atc: AtcMoment[]; marks: MomentMarks; touchdown: TouchdownWind; rough: RoughMoments; reason: Reason | null;
}
/** One side of two that stand beside each other: the middle G, how many were stable at 1,000 ft and the middle start of descent (minutes, plus is late). Each is null under 8 flights that have it, and while one is still to come. */
export interface SetSide { count: number; g: AnswerFigure; stable: AnswerFigure; descent: AnswerFigure }
/**
 * `GET /api/insights/set?q=`: the flights behind a number, their `ids` newest first as in `Insights.logbook`. `count` is null while `unread` flights of the book are still to be read.
 * `toCome`: the ids of those still being worked out, so it is not known yet; `cantTell`: how many can't be told. Neither is among them. `type` is null, and nothing stands beside them, unless all are on one type.
 */
export interface FlightSetView { set: string; count: number | null; ids: string[]; cantTell: number; toCome: string[]; type: string | null; these: SetSide | null; others: SetSide | null; unread: number }
/** The flight that has the most of something, over the `counted` it can be told of. `asMuch`: later flights with the same. */
export interface Most { flight: { id: string; date: string; from: string | null; to: string | null; value: number; g: number | null } | null; counted: number; of: number; asMuch: number; waits: boolean }
/** A month, or a year with `month` null. */
export interface Chapter {
  year: number; month: number | null; from: string; through: string; flights: number; waiting: number; imported: number; airMinutes: Figure;
  firstLandings: { id: string; date: string; code: string; withWayPoint: boolean; earlierUnknown: boolean }[]; longest: Most; across: Most;
  route: { a: string; b: string; flights: number; asOften: number } | null; routed: number; stable: StableShare; pushbackMinutes: Figure;
  sets?: Sets<'flights' | 'route.flights' | 'stable.stable' | 'stable.judged'> | null;
}
/** `airMinutes`: January to December. `waits`: a flight on the type is still being worked out. */
export interface ChapterYear { year: Chapter; airMinutes: Figure[]; touchdowns: { type: string; g: Figure; rate: Figure; waits: boolean }[]; noType: number }
export interface Marks { longest: Most; across: Most; ahead: Most; run: number | null; next: { flights: number; toGo: number }; waiting: number; unreadable: number }
export interface Insights {
  method: string; scoreMethod: string; now: string; today: string; flights: number; unreadable: number; through: string | null;
  /** Flights that are still being worked out. `withoutValues`: of these, the ones no middle, no run and no best can rest on yet; the others lack only what is new, such as the runway. `unread`: the ones still to be read. */
  waiting: number; withoutValues: number; unread: number;
  band: Band;
  /** `latest`: the newest flight's debrief, null without one or when it can't be read. `run`: soft or good landings in a row, null below 3 flights. */
  home: { week: WeekView; scores: ScorePoint[]; form: FormView; latest: Debrief | null; run: { now: number; longest: number } | null; /** The same of the scores and their median. */ scoresMixed: boolean };
  you: {
    since: string | null; online: number; scenarioUnknown: number; blockMinutes: Figure; latelySince: string; latelyMinutes: number;
    rate: { last10: Figure; first10: number | null; rangeFrom: number | null; rangeTo: number | null };
    stable: StableShare; airports: number; trend: TrendView; squares: LandingSquare[]; sets?: Sets<'stable.stable' | 'stable.judged'> | null;
    calendar: { from: string; to: string; days: { date: string; flights: number; imported: number; sets?: Sets<'flights'> | null }[] };
    hours: { firstHour: number; lastHour: number; cells: { weekday: number; hour: number; flights: number; imported: number }[]; noStart: number; /** By each hour, 0 to 23, and by weekday, Monday first. */ byHour?: StartCount[]; byWeekday?: StartCount[] };
    milestones: InsightMilestone[]; next: { hours: number; toGo: number; /** Null while flights wait. */ streak: { landings: number; toGo: number } | null } | null;
    byAircraft: { months: string[]; series: { name: string | null; other: boolean; minutes: number[] }[] };
  };
  types: TypeCard[];
  airports: { airports: AirportStats[]; routes: RouteStats[]; places: MapPlace[]; home: string | null };
  evenings: {
    last: Evening | null; bars: { id: string; date: string; minutes: number; median: number | null; latest: boolean }[]; median: Figure;
    caught: { catches: number; days: number; items: CaughtItem[] };
  };
  logbook: LogRow[];
  /** The flights that were stopped, each with its place in the list of all, the newest being 0. In `logbook` and in the numbers they are not: only the hours count them. */
  stopped?: { at: number; row: LogRow }[];
  coaching: Coaching;
  /** Null without an import. */
  imported: ImportedView | null;
  /** The newest flight beside the ones before it. Null without a flight. */
  last: { id: string; usual: UsualOfFlight; account: Account } | null;
  /** Of the flight that is planned or booked; without one `flyNext` is set. Never both. */
  before: BeforeYouGo | null; flyNext: FlyNext | null;
  /** `goesWith` counts over all types: `ofTypes` of the `types` flown. */
  answers: AnswersView;
  /** The newest first. Empty until `unread` is 0. */
  chapters: { months: Chapter[]; years: ChapterYear[]; unreadable: number; unread: number };
  /** Null with too few flights, and while some are still to be read. */
  marks: Marks | null;
  /** The order of `LogRow.measures`. */
  measures: MeasureId[];
}
export interface ImportedRow { date: string; from: string | null; to: string | null; onlineMinutes: number }
/** The VATSIM sessions brought in; `sessions` leaves out those wayPoint also recorded, which `alsoRecorded` counts. */
export interface ImportedView {
  method: string; source: string; broughtInAt: string; sessions: number; alsoRecorded: number; withRoute: number; noRoute: number;
  onlineMinutes: number; since: string | null; airports: number; online: { online: number; of: number }; rows: ImportedRow[];
}

// The history the pilot reads from VATSIM (WayPoint.App/HistoryService.cs).
export interface HistoryPreview {
  stamp: string; readAt: string; sessions: number; new: number; onlineMinutes: number; first: string | null; last: string | null;
  withRoute: number; gainRoute: number; pilotHours: number | null; filingsTold: boolean; controllers: number; unfinished: number;
  unreadable: number; rows: number; total: number | null; incomplete: string | null;
}
export interface HistoryState {
  hasId: boolean; state: 'idle' | 'reading' | 'preview' | 'failed'; read: number | null; total: number | null; problem: string | null;
  preview: HistoryPreview | null; kept: { sessions: number; onlineMinutes: number; at: string } | null;
  /** Only in the answer to a bring-in. */
  added: number | null;
}
