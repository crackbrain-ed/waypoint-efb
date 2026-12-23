// Light, sky and weather at the two airports, and the foot that says them in words.
import type { ValueRow } from '../rows.ts';

// Each airport is read by its own report; the departure's reader stands for both, as the two hold the same fields.
const PLACES = [{ source: 'AirportInfo.latitude', task: 'C4' }, { source: 'AirportInfo.longitude', task: 'C4' }] as const;
const SIM_TIME = [{ source: 'values.simTime', task: 'C2' }] as const;
const LIGHT = [...PLACES, ...SIM_TIME] as const;
const NOTHING = { says: 'nothing drawn' } as const;
const GROUND = { says: 'the ground tone' } as const;
const NONE = { sign: 'No report' } as const;

export const weather = {
  'wx.name': { shows: 'Airport code and name', reads: ['live.weatherIcao', 'airports.name'], page: "the draft's airports, before a flight", shape: ['airports.airportLine'], missing: { says: 'the code only' }, pace: 'once', until: 'E6' },
  'wx.brief': { shows: 'Wind, runway, visibility, cloud and QNH, with icons and words', reads: ['live.weatherFrom', 'live.weatherTo', 'live.weatherReport', 'live.weatherWhy'], shape: ['weatherWords.weatherCard'], missing: NONE, stale: { says: 'its age beside the name' }, pace: '15 s', until: 'E12' },
  'wx.metar': { shows: 'The original text', reads: ['live.weatherText'], shape: ['text'], missing: NONE, stale: { says: 'its age beside the name' }, pace: '15 s', until: 'E12' },
  'wx.source': { shows: 'Source and age', reads: ['live.weatherSource', 'live.weatherAt', 'live.weatherReadAt', 'live.weatherLetter'], shape: ['weatherWords.sourceWords', 'wire/format.ts'], missing: 'hide', pace: '15 s', until: 'E12' },
  'wx.differs': { shows: 'The sim differs from the report', reads: ['live.weatherDiffers'], shape: ['weatherWords.differsWords'], missing: 'hide', pace: '15 s', until: 'E12' },
  'wx.light.dep': {
    shows: "The light at the departure, at the planned off blocks; from off blocks on at the sim's time", reads: ['live.planOffBlocks', 'lists.departs'], page: "the draft's time, before a plan",
    shape: ['stage/sun.ts', 'stage/light.ts'], missing: GROUND, pace: 'minute', newInCore: LIGHT, until: 'E6',
  },
  'wx.light.arr': {
    shows: 'The light at the arrival, at the planned landing', reads: ['live.planLanding', 'live.landingAbout', 'lists.arrives'],
    shape: ['stage/sun.ts', 'stage/light.ts'], missing: GROUND, pace: 'minute', newInCore: LIGHT, until: 'E6',
  },
  'wx.clear': { shows: 'Clear sky: the light and nothing over it', reads: ['live.noClouds', 'live.clouds', 'live.weatherUnread'], shape: ['stage/weather.ts'], missing: NOTHING, stale: NOTHING, pace: '15 s', until: 'E6' },
  'wx.cloud': { shows: 'Cloud by its cover, at its height above the field', reads: ['live.clouds'], shape: ['stage/weather.ts', 'weatherWords.cloudWords'], missing: NOTHING, stale: NOTHING, pace: '15 s', until: 'E6' },
  'wx.rain': { shows: 'Rain, drizzle, showers; light or heavy', reads: ['live.weatherCodes'], shape: ['stage/weather.ts', 'weatherWords.codeWords'], missing: NOTHING, stale: NOTHING, pace: '15 s', until: 'E6' },
  'wx.snow': { shows: 'Snow and snow grains', reads: ['live.weatherCodes'], shape: ['stage/weather.ts', 'weatherWords.codeWords'], missing: NOTHING, stale: NOTHING, pace: '15 s', until: 'E6' },
  'wx.fog': { shows: 'Fog, mist, haze, low visibility', reads: ['live.weatherCodes', 'live.visibility', 'live.visibilityLowest'], shape: ['stage/weather.ts', 'weatherWords.visibilityWords'], missing: NOTHING, stale: NOTHING, pace: '15 s', until: 'E6' },
  'wx.storm': { shows: 'Thunderstorm', reads: ['live.weatherCodes', 'live.cloudKinds'], shape: ['stage/weather.ts', 'weatherWords.codeWords'], missing: NOTHING, stale: NOTHING, pace: '15 s', until: 'E6' },
  'wx.wind': { shows: 'Wind at the airport: an arrow, and a second mark for gusts', reads: ['live.wind', 'live.windKt', 'live.windGust', 'live.windVariable'], shape: ['stage/wind.ts', 'weatherWords.windWords'], missing: { says: 'no arrow, the words say it' }, stale: NOTHING, pace: '15 s', until: 'E6' },
  'wx.city': { shows: 'City picture behind the airport', reads: ['live.weatherIcao'], shape: ['skyline.skylineOf'], missing: { says: 'the airfield drawing' }, pace: 'once', until: 'E6' },

  'foot.local': {
    shows: 'Local time at the airport', reads: ['live.now'], shape: ['wire/zone.ts'], missing: { says: 'Zulu only' }, pace: 'minute',
    newInCore: [{ source: 'Plan.originZone', task: 'C7' }, { source: 'Plan.destinationZone', task: 'C7' }], until: 'E12',
  },
  'foot.zulu': { shows: 'Zulu time at the airport: now, and the landing', reads: ['live.now', 'live.landingAbout', 'live.planLanding'], shape: ['stage/foot.ts'], missing: { says: 'now, with the word "now"' }, pace: 'minute', until: 'E12' },
  'foot.daydark': { shows: 'Landing by day, in the dark, with the sun just up or going down', reads: ['live.now', 'live.landingAbout'], shape: ['stage/foot.ts', 'stage/sun.ts'], missing: { says: 'only "landing"' }, pace: 'minute', newInCore: LIGHT, until: 'E12' },
  'foot.wind': {
    shows: 'Wind, gusts, and the part across the runway', reads: ['live.wind', 'live.windKt', 'live.windGust'], shape: ['stage/foot.ts', 'weatherWords.windWords'], missing: 'hide', pace: '15 s',
    newInCore: [{ source: 'AirportWeather.acrossKt', task: 'C7' }, { source: 'AirportWeather.acrossGustKt', task: 'C7' }, { source: 'AirportWeather.acrossSide', task: 'C7' }], until: 'E12',
  },
  'foot.vis': { shows: 'Visibility', reads: ['live.visibility', 'live.visibilityLowest'], shape: ['weatherWords.visibilityWords'], missing: 'hide', pace: '15 s', until: 'E12' },
  'foot.cloud': { shows: 'Cloud: the lowest broken or overcast base', reads: ['live.clouds'], shape: ['weatherWords.cloudWords'], missing: 'hide', pace: '15 s', until: 'E12' },
  'foot.then': { shows: 'What the forecast has for the landing, where it differs', reads: ['live.weatherTo'], shape: ['stage/foot.ts'], missing: { says: 'nothing beside it' }, pace: '15 s', newInCore: [{ source: 'AirportWeather.atLanding', task: 'C7' }], until: 'E12' },
  'foot.rwy': { shows: 'Runway and approach', reads: ['live.weatherReport', 'live.approaches', 'live.atisFrom', 'live.atisTo'], shape: ['weatherWords.approachWords', 'openLeg.runwayOf'], missing: 'hide', pace: '15 s', until: 'E12' },
  'foot.qnh': { shows: 'QNH, with the transition level at the destination', reads: ['live.qnh', 'live.transitionLevel'], shape: ['weatherWords.weatherCard'], missing: 'hide', pace: '15 s', until: 'E12' },
  'foot.atis': { shows: 'ATIS letter, and that it is new', reads: ['live.weatherLetter', 'live.weatherWas', 'live.weatherSource'], shape: ['stage/foot.ts'], missing: 'hide', stale: { says: 'hidden' }, pace: '15 s', until: 'E12' },

  'sky.page': {
    shows: 'The one sky behind the whole page', reads: ['live.planFixes', 'live.planFixPlaces', 'live.planFixMinutes'], shape: ['stage/sun.ts', 'stage/light.ts', 'stage/sky.ts'],
    missing: { says: 'the flat ground tone' }, pace: 'minute', newInCore: LIGHT, until: 'E6',
  },
  'sky.mark': { shows: 'Sunset or sunrise on the route, with its UTC time', reads: ['live.planFixPlaces', 'live.planFixMinutes', 'live.planTakeOff'], shape: ['stage/sun.ts'], missing: { says: 'no mark' }, pace: 'once', newInCore: SIM_TIME, until: 'E6' },
  'sky.other': { shows: 'The same sky on the other pages', reads: ['live.now'], page: 'the last known place', shape: ['stage/light.ts'], missing: { says: 'the flat ground tone' }, pace: 'snap', newInCore: PLACES, until: 'E6' },
} as const satisfies Record<string, ValueRow>;
