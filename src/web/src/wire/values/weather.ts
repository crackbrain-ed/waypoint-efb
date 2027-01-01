// Light, sky and weather at the two airports, and the foot that says them in words.
import type { ValueRow } from '../rows.ts';

// Each airport is read by its own report; the departure's reader stands for both, as the two hold the same fields.
const NOTHING = { says: 'nothing drawn' } as const;
const GROUND = { says: 'the ground tone' } as const;
const NONE = { sign: 'No weather report' } as const;

export const weather = {
  'wx.name': { shows: 'Airport code and name', reads: ['live.weatherIcao', 'airports.name'], page: "the draft's airports, before a flight", shape: ['airports.airportLine'], missing: { says: 'the code only' }, pace: 'once' },
  'wx.brief': { shows: 'Wind, runway, visibility, cloud and QNH, with icons and words', reads: ['live.weatherFrom', 'live.weatherTo', 'live.weatherReport', 'live.weatherWhy', 'live.brief'], shape: ['stage/foot.ts', 'stage/footList.ts'], missing: NONE, stale: { says: 'a clock and its time beside the name' }, pace: '15 s' },
  'wx.metar': { shows: 'The original text', reads: ['live.weatherText'], shape: ['text'], missing: NONE, stale: { says: 'a clock and its time beside the name' }, pace: '15 s' },
  'wx.source': { shows: 'Source and age', reads: ['live.weatherSource', 'live.weatherAt', 'live.weatherReadAt', 'live.weatherLetter'], shape: ['stage/weather.ts', 'wire/names.ts', 'wire/format.ts'], missing: 'hide', pace: '15 s' },
  'wx.differs': { shows: 'The sim differs from the report', reads: ['live.weatherDiffers'], shape: ['weatherWords.differsWords'], missing: 'hide', pace: '15 s' },
  'wx.light.dep': {
    shows: "The light at the departure, at the planned off blocks, or now once that has gone by; from off blocks on at the sim's time", reads: ['live.planOffBlocks', 'lists.departs', 'airports.lat', 'airports.lon', 'live.simTime'], page: "the draft's time, before a plan",
    shape: ['stage/sun.ts', 'stage/light.ts'], missing: GROUND, pace: 'minute',
  },
  'wx.light.arr': {
    shows: 'The light at the arrival, at the landing to expect', reads: ['live.planLanding', 'live.landingAbout', 'live.weatherAtLanding', 'lists.arrives', 'airports.lat', 'airports.lon', 'live.simTime'],
    shape: ['stage/sun.ts', 'stage/light.ts'], missing: GROUND, pace: 'minute',
  },
  'wx.clear': { shows: 'Clear sky: the light and nothing over it', reads: ['live.noClouds', 'live.clouds', 'live.weatherUnread'], shape: ['stage/weather.ts'], missing: NOTHING, stale: NOTHING, pace: '15 s' },
  'wx.cloud': { shows: 'Cloud by its cover, at its height above the field', reads: ['live.clouds'], shape: ['stage/weather.ts', 'weatherWords.cloudWords'], missing: NOTHING, stale: NOTHING, pace: '15 s' },
  'wx.rain': { shows: 'Rain, drizzle, showers; light or heavy', reads: ['live.weatherCodes'], shape: ['stage/weather.ts', 'weatherWords.codeWords'], missing: NOTHING, stale: NOTHING, pace: '15 s' },
  'wx.snow': { shows: 'Snow and snow grains', reads: ['live.weatherCodes'], shape: ['stage/weather.ts', 'weatherWords.codeWords'], missing: NOTHING, stale: NOTHING, pace: '15 s' },
  'wx.fog': { shows: 'Fog, mist, haze, low visibility', reads: ['live.weatherCodes', 'live.visibility', 'live.visibilityLowest'], shape: ['stage/weather.ts', 'weatherWords.visibilityWords'], missing: NOTHING, stale: NOTHING, pace: '15 s' },
  'wx.storm': { shows: 'Thunderstorm', reads: ['live.weatherCodes', 'live.cloudKinds'], shape: ['stage/weather.ts', 'weatherWords.codeWords'], missing: NOTHING, stale: NOTHING, pace: '15 s' },
  'wx.wind': { shows: 'Wind at the airport: an arrow, and a second mark for gusts', reads: ['live.wind', 'live.windKt', 'live.windGust', 'live.windVariable'], shape: ['stage/weather.ts'], missing: { says: 'no arrow, the words say it' }, stale: NOTHING, pace: '15 s' },
  'wx.city': { shows: 'City picture behind the airport', reads: ['live.weatherIcao'], shape: ['skyline.skylineOf'], missing: { says: 'the airfield drawing' }, pace: 'once' },

  'foot.local': {
    shows: 'Local time at the airport', reads: ['live.now', 'live.zoneFrom', 'live.zoneTo'], shape: ['wire/zone.ts'], missing: { says: 'Zulu only' }, pace: 'minute',
  },
  'foot.zulu': { shows: 'Zulu time at the airport: now, and the landing', reads: ['live.now', 'live.landingAbout', 'live.planLanding', 'live.figures', 'live.weatherAtLanding'], shape: ['stage/foot.ts', 'stage/linePlace.ts'], missing: { says: 'now, with the word "now"' }, pace: 'minute' },
  'foot.daydark': { shows: 'Landing by day, in the dark, with the sun just up or going down', reads: ['live.now', 'live.landingAbout', 'airports.lat', 'airports.lon', 'live.simTime'], shape: ['stage/foot.ts', 'stage/sun.ts'], missing: { says: 'only "landing"' }, pace: 'minute' },
  'foot.temp': { shows: 'Temperature and dew point, in the list of the foot', reads: ['live.weatherReport'], shape: ['stage/footList.ts', 'weatherWords.weatherCard'], missing: 'hide', pace: '15 s' },
  'foot.qnh.inhg': { shows: 'QNH in inHg where the report gives it, in the list of the foot', reads: ['live.weatherReport'], shape: ['stage/footList.ts', 'weatherWords.weatherCard'], missing: 'hide', pace: '15 s' },
  'foot.said': { shows: 'What else the report says, in words: wind shear as a caution, there and on the page, what comes next, what was before, what was not measured or not read, and what kind of report it is', reads: ['live.weatherReport', 'live.weatherUnread'], shape: ['stage/footList.ts', 'weatherWords.weatherCard'], missing: 'hide', pace: '15 s' },
  'foot.wind': {
    shows: 'Wind, gusts, and the part across the runway', reads: ['live.wind', 'live.windKt', 'live.windGust', 'live.windAcross', 'live.windAcrossGust', 'live.windAcrossSide'],
    shape: ['stage/foot.ts', 'weatherWords.windWords'], missing: 'hide', pace: '15 s',
  },
  'foot.vis': { shows: 'Visibility', reads: ['live.visibility', 'live.visibilityLowest'], shape: ['weatherWords.visibilityWords'], missing: 'hide', pace: '15 s' },
  'foot.cloud': { shows: 'Cloud: the lowest broken or overcast base', reads: ['live.clouds'], shape: ['weatherWords.cloudWords'], missing: 'hide', pace: '15 s' },
  'foot.then': { shows: 'What the forecast has for the landing, where it differs', reads: ['live.weatherAtLanding'], shape: ['stage/foot.ts', 'stage/footList.ts'], missing: { says: 'nothing beside it' }, pace: '15 s' },
  'foot.rwy': { shows: 'Runway and approach', reads: ['live.weatherReport', 'live.approaches', 'live.atisFrom', 'live.atisTo'], shape: ['weatherWords.approachWords', 'openLeg.runwayOf'], missing: 'hide', pace: '15 s' },
  'foot.qnh': { shows: 'QNH, with the transition level at the destination', reads: ['live.qnh', 'live.transitionLevel'], shape: ['weatherWords.weatherCard'], missing: 'hide', pace: '15 s' },
  'foot.atis': { shows: 'ATIS letter, and that it is new', reads: ['live.weatherLetter', 'live.weatherWas', 'live.weatherSource', 'live.online'], shape: ['stage/foot.ts'], missing: 'hide', stale: { says: 'hidden' }, pace: '15 s' },

  'sky.page': {
    shows: 'The one sky behind the whole page', reads: ['live.planFixes', 'live.planFixPlaces', 'live.planFixMinutes', 'airports.lat', 'airports.lon', 'live.simTime'], shape: ['stage/sun.ts', 'stage/light.ts', 'stage/sky.ts'],
    missing: { says: 'the flat ground tone' }, pace: 'minute',
  },
  'sky.mark': { shows: 'Sunset or sunrise on the route, with its UTC time', reads: ['live.planFixPlaces', 'live.planFixMinutes', 'live.planTakeOff', 'live.simTime'], shape: ['stage/sun.ts'], missing: { says: 'no mark' }, pace: 'once' },
  'sky.other': { shows: 'The same sky on the other pages', reads: ['live.now', 'airports.lat', 'airports.lon'], page: 'the last known place', shape: ['stage/light.ts'], missing: { says: 'the flat ground tone' }, pace: 'snap' },
} as const satisfies Record<string, ValueRow>;
