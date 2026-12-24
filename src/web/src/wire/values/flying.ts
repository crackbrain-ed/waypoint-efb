// The flight: at the stand, taxi, climb, cruise, descent, approach, and taxi in.
import type { ValueRow } from '../rows.ts';

const FUEL = { sign: 'Fuel, no reading' } as const;

export const flying = {
  'std.off': { shows: 'Off blocks in so many minutes', reads: ['live.planOffBlocks', 'live.now'], shape: ['flightBand.offBlockMinutes', 'flightBand.offBlockTone'], missing: 'hide', pace: 'snap', until: 'E1' },
  'std.pax': { shows: 'On board, of how many', reads: ['live.boarded', 'live.passengersPlanned'], shape: ['openLeg.services'], missing: { says: 'the state as a word, no count' }, stale: 'mute', pace: 'snap', until: 'E1' },
  'std.fuel': { shows: 'Fuel, of the plan', reads: ['live.fuelNow', 'live.fuelPlanned'], shape: ['openLeg.services'], missing: FUEL, stale: 'mute', pace: 'snap', until: 'E1' },
  // No field gives a weight: it is a percentage.
  'std.cargo': { shows: 'Cargo, in per cent', reads: ['live.cargo'], shape: ['openLeg.services'], missing: { says: 'the state as a word' }, stale: 'mute', pace: 'snap', until: 'E1' },
  'std.rwy': { shows: 'Runway, and the wind against it', reads: ['live.atisFrom', 'live.runwayFrom', 'live.planRunwayFrom', 'live.weatherReport'], shape: ['openLeg.runwayOf', 'weatherWords.alongKt', 'weatherWords.noseWords'], missing: 'hide', pace: '15 s', until: 'E1' },
  'txo.gs': { shows: 'Ground speed', reads: ['live.groundSpeed'], shape: ['wire/format.ts'], missing: 'hide', stale: 'mute', pace: 'snap', until: 'E1' },
  'txo.wind': { shows: 'Wind, with its arrow', reads: ['live.windFrom', 'live.windSpeed'], shape: ['wire/format.ts', 'stage/wind.ts'], missing: 'hide', stale: 'mute', pace: 'snap', until: 'E1' },
  'txo.alt': { shows: 'The altimeter setting', reads: ['live.altimeter'], shape: ['stage/altimeter.ts'], missing: { sign: 'not read' }, stale: { sign: 'not read' }, pace: 'snap', until: 'E4' },
  // Without one its place closes. The sign stands only while the squawk is checked.
  'txo.squawk': { shows: 'Squawk', reads: ['live.squawk'], shape: ['text'], missing: { sign: 'Squawk: ask ATC' }, pace: '15 s', until: 'E1' },
  'txo.toff': { shows: 'Take-off in so many minutes', reads: ['live.planTakeOff', 'live.now'], shape: ['stage/minutes.ts'], missing: 'hide', pace: 'snap', until: 'E1' },

  'air.level': { shows: 'Level', reads: ['live.pressureAltitude', 'live.altitude', 'live.plannedLevel'], shape: ['openLeg.level', 'wire/format.ts'], missing: 'hide', stale: 'mute', pace: 'snap', until: 'V1' },
  'air.level.plan': { shows: 'Under the level: the level the plan has here, else its cruise level', reads: ['live.plannedLevel', 'live.plan'], shape: ['openLeg.level'], missing: 'hide', pace: 'snap', until: 'V1' },
  'air.alt': { shows: 'The altimeter setting beside the level', reads: ['live.altimeter'], shape: ['stage/altimeter.ts'], missing: { sign: 'not read' }, stale: { sign: 'not read' }, pace: 'snap', until: 'E4' },
  'air.ias': { shows: 'Indicated speed and Mach', reads: ['live.indicatedSpeed', 'live.mach'], shape: ['openLeg.machText'], missing: 'hide', stale: 'mute', pace: 'snap', until: 'V1' },
  'air.gs': { shows: 'Ground speed', reads: ['live.groundSpeed'], shape: ['wire/format.ts'], missing: 'hide', stale: 'mute', pace: 'snap', until: 'V1' },
  'air.wind': { shows: 'Wind, with its arrow against the track', reads: ['live.windFrom', 'live.windSpeed', 'live.track'], shape: ['wire/format.ts', 'stage/values.ts'], missing: 'hide', stale: 'mute', pace: 'snap', until: 'V1' },
  'air.vs': { shows: 'Climbing or descending, ft/min', reads: ['live.verticalSpeed'], shape: ['wire/format.ts'], missing: 'hide', stale: 'mute', pace: 'snap', until: 'E1' },
  // The sim's figure is not proven to be the aircraft's own (plan.ts), so the plan's stands there and says so.
  'air.fuel': { shows: "The plan's fuel here, marked as the plan's; none in a free flight", reads: ['live.plannedFuelHere'], shape: ['stage/values.ts'], missing: FUEL, stale: 'mute', pace: 'snap', until: 'V1' },
  'air.eta': { shows: 'Landing, about, with Z', reads: ['live.landingAbout'], shape: ['wire/format.ts'], missing: 'hide', stale: 'mute', pace: 'snap', until: 'V1' },
  'air.togo': { shows: 'To go', reads: ['live.toGo', 'live.notPlaced'], shape: ['wire/format.ts'], missing: 'hide', stale: 'mute', pace: 'snap', until: 'V1' },
  'air.toc': { shows: 'Top of climb in so many minutes', reads: ['live.topOfClimbMinutes', 'live.topOfClimbAbout'], shape: ['openLeg.openLeg'], missing: { says: 'no sentence' }, pace: 'snap', until: 'E1' },
  'air.tod': { shows: 'Top of descent: time and minutes', reads: ['live.topOfDescentAbout', 'live.topOfDescentMinutes'], shape: ['openLeg.openLeg'], missing: 'hide', pace: 'snap', until: 'E1' },
  'air.run': { shows: 'The runway in so many miles', reads: ['live.atisTo', 'live.runwayTo', 'live.planRunwayTo', 'live.toGo'], shape: ['openLeg.runwayOf'], missing: { says: 'To go' }, stale: 'mute', pace: 'snap', until: 'E1' },
  'air.flaps': { shows: 'Flaps, in the list of the stage', reads: ['live.flaps', 'live.flapName'], shape: ['openLeg.flapsText'], missing: 'hide', stale: 'mute', pace: 'snap', until: 'E1' },
  'air.next': { shows: 'The next point, its distance and level', reads: ['live.nextPoint', 'live.upcoming'], shape: ['openLeg.openLeg'], missing: 'hide', pace: 'snap', until: 'E1' },
  'air.turb': { shows: 'The stretch of turbulence, and its sentence', reads: ['live.warning', 'live.sectorWarnings'], shape: ['brief.warningSay', 'sectorWeather.warningLine'], missing: { says: 'nothing drawn' }, pace: 'step', until: 'V1' },
  'air.storms': { shows: 'The stretch of storms, with its word', reads: ['live.warningKind', 'live.sectorWarnings'], shape: ['brief.warningSay', 'stage/linePlace.ts'], missing: { says: 'nothing drawn' }, pace: 'step', until: 'E6' },
  'air.windahead': { shows: 'The wind ahead, marked as the plan', reads: ['live.sectorWinds'], shape: ['stage/wind.ts'], missing: { says: 'none ahead' }, pace: 'step', until: 'E6' },
  'air.descent': { shows: 'Whether the descent is as planned', reads: ['live.brief', 'live.briefKind'], shape: ['brief.briefBox'], missing: { says: 'no sentence' }, pace: 'snap', until: 'E1' },
  'air.wrongalt': { shows: 'What to set on the altimeter', reads: ['live.altimeter'], shape: ['stage/altimeter.ts'], missing: { says: 'no warning' }, stale: { says: 'no warning' }, pace: 'snap', until: 'E4' },

  // In a list, one press away. A row for each fact behind a value, and for what has no value of its own on the screen.
  'air.autopilot': { shows: 'The autopilot: on, off, or why nobody can say', reads: ['live.autopilot'], shape: ['stage/more.ts'], missing: { says: 'the reason, no state' }, stale: { says: 'when it was read last' }, pace: 'snap', until: 'B4' },
  'more.source': { shows: 'What a value is read from, and when', reads: ['live.simReadAt', 'live.planTakenAt', 'live.now'], shape: ['stage/more.ts', 'stage/old.ts', 'wire/names.ts'], missing: { says: 'the source alone' }, stale: { says: 'when it was read last' }, pace: 'snap', until: 'B4' },
  'more.method': { shows: 'How a value is measured', reads: ['live.planConverted'], shape: ['stage/more.ts'], missing: 'never', pace: 'once', until: 'B4' },
  'more.why': { shows: 'Why a value is not shown', reads: ['live.notPlaced', 'live.pressureAltitude', 'live.indicatedSpeed', 'live.groundSpeed', 'live.windSpeed', 'live.outsideAir'], shape: ['stage/more.ts'], missing: 'hide', pace: 'snap', until: 'B4' },
  'more.togo.in': { shows: 'To go, as a time', reads: ['live.toGoMinutes'], shape: ['stage/more.ts'], missing: 'hide', stale: { says: 'when it was read last' }, pace: 'snap', until: 'B4' },
  'more.wind.nose': { shows: 'The wind against the track', reads: ['live.windFrom', 'live.windSpeed', 'live.track'], shape: ['weatherWords.noseWords'], missing: 'hide', stale: { says: 'no row' }, pace: 'snap', until: 'B4' },
  'more.oat': { shows: 'The outside air at the aircraft', reads: ['live.outsideAir'], shape: ['weatherWords.temperatureWords'], missing: 'hide', stale: { says: 'when it was read last' }, pace: 'snap', until: 'B4' },
  'more.track': { shows: 'The track, true', reads: ['live.track'], shape: ['wire/format.ts'], missing: 'hide', stale: { says: 'when it was read last' }, pace: 'snap', until: 'B4' },
  'more.air': { shows: 'How long it is in the air', reads: ['live.takeOffAt', 'live.simReadAt', 'live.simSince'], shape: ['stage/more.ts'], missing: 'hide', stale: { says: 'it stands at the last reading' }, pace: 'snap', until: 'B4' },
  'more.flown': { shows: 'The distance flown, where the way to go is not known', reads: ['live.flown'], shape: ['stage/more.ts'], missing: 'hide', stale: { says: 'when it was read last' }, pace: 'snap', until: 'B4' },
  'more.fuel.landing': { shows: "The plan's landing fuel", reads: ['live.planLandingFuel'], shape: ['stage/more.ts'], missing: 'hide', pace: 'once', until: 'B4' },

  'txi.onb': { shows: 'On blocks in so many minutes', reads: ['live.planOnBlocks', 'live.now'], shape: ['stage/minutes.ts'], missing: 'hide', pace: 'snap', until: 'E1' },
  'txi.land': { shows: 'Touchdown: G with its word, the landing rate beside it', reads: ['live.touchdownRate'], shape: ['score.touchdownSay'], missing: 'hide', pace: 'once', newInCore: [{ source: 'Touchdown.word', task: 'C9' }], until: 'E1' },
  'txi.fuel': { shows: 'Fuel left', reads: ['live.fuel'], shape: ['wire/format.ts'], missing: FUEL, stale: 'mute', pace: 'snap', until: 'E1' },
  'txi.freq': { shows: "The tower's or the ground's frequency", reads: ['live.stationsFrom', 'live.stationsTo', 'live.atcHere'], shape: ['openLeg.atcBox'], missing: { sign: "Can't see ATC" }, stale: { sign: "Can't see ATC" }, pace: '15 s', until: 'E3' },
} as const satisfies Record<string, ValueRow>;
