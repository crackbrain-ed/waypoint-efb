// Before the flight: the form, its cases, the recent flights, and the events.
import type { ValueRow } from '../rows.ts';


export const before = {
  'pre.hello': { shows: 'The greeting, with the name on the PC', reads: ['setup.callMe'], shape: ['stage/form.ts'], missing: { says: 'Hi, where do you want to go today?' }, pace: 'press' },
  'pre.how': {
    shows: 'Fly with: the airline, an own route, a free flight', reads: ['live.scenarios', 'lists.airline', 'lists.airlines'], shape: ['viewModel.switchesOf', 'flyModel.airlineName'],
    missing: { says: 'a way that is not set up is not listed' }, pace: 'press',
  },
  'pre.how.note': { shows: 'How many flights leave here, and where the airline has the pilot', reads: ['lists.flights', 'lists.cut', 'live.airlineAirport'], shape: ['flyModel.airlineSays', 'stage/form.ts'], missing: 'hide', pace: 'press' },
  'pre.flight': { shows: 'The flight: callsign, route, time', reads: ['lists.flights'], shape: ['airlineRows.ordered', 'airlineRows.matching'], missing: { says: 'Choose' }, pace: 'press' },
  'pre.flight.dist': { shows: 'The distance in a row', reads: ['airports.icao', 'airports.lat', 'airports.lon'], shape: ['airports.distanceNm', 'stage/between.ts'], missing: 'hide', pace: 'once' },
  'pre.craft': { shows: 'Registration and type', reads: ['lists.fleet', 'live.offerAircraft'], shape: ['flyModel.fleetGroups', 'stage/form.ts'], missing: { says: 'Choose' }, pace: 'press' },
  'pre.craft.note': { shows: 'In the sim, or booked by someone', reads: ['live.offerAircraft', 'live.offerScan', 'lists.bookedByAnother'], shape: ['flyModel.isOf', 'flyModel.fitting'], missing: 'hide', pace: 'press' },
  'pre.type': { shows: "The type the planner has for the aircraft, where the aircraft does not tell it", reads: ['live.offer'], page: 'the draft', shape: ['startFields.fieldsOf', 'startFields.typeOk'], missing: { says: 'Choose' }, pace: 'press' },
  'pre.dep': { shows: 'Off blocks, with Z', reads: ['lists.departs', 'live.offerDeparture', 'live.now'], shape: ['stage/form.ts', 'startFields.normaliseDeparture', 'startFields.soonest', 'startFields.minutesFrom', 'startFields.inWords'], missing: { says: "company time, or the offer's time" }, pace: 'press' },
  'pre.dep.options': { shows: 'How long it is until then, for a flight of your own', reads: ['live.now'], shape: ['stage/form.ts', 'startFields.minutesFrom', 'startFields.inWords'], missing: 'never', pace: 'snap' },
  'pre.net': { shows: 'Network', reads: ['live.scenarios'], shape: ['viewModel.isOnline', 'viewModel.switchesOf'], missing: 'never', pace: 'press' },
  'pre.from': { shows: 'From', reads: ['live.offerFrom', 'live.offerNear', 'live.offerFlown'], shape: ['flyModel.simAirport', 'flyModel.airportSays'], missing: { says: 'Choose' }, pace: 'snap' },
  'pre.to': { shows: 'To', reads: ['live.offerFlown'], page: 'the draft', shape: ['startFields.draftOf', 'stage/form.ts'], missing: { says: 'Choose, or Anywhere for a free flight' }, pace: 'press' },
  'pre.call': { shows: 'Callsign', reads: ['live.offerCallsign'], page: 'the draft', shape: ['startFields.cleanCallsign', 'startFields.callsignOk'], missing: { says: 'Choose online, Not needed offline' }, pace: 'press' },
  'pre.prof': { shows: "The planner's profile of the aircraft", reads: ['profiles.listed', 'profiles.saved', 'profiles.remembered'], shape: ['useProfiles.useProfiles'], missing: { says: 'Default' }, pace: 'press' },
  'pre.set': { shows: 'What the airline has set: passengers, level, alternate', reads: ['lists.figures'], shape: ['stage/form.ts'], missing: 'hide', pace: 'press' },
  'pre.mid': { shows: 'Distance and time between the airports', reads: ['live.planFixes', 'live.planTakeOff', 'live.planLanding', 'lists.duration', 'airports.lat', 'airports.lon'], shape: ['airports.distanceNm', 'stage/between.ts'], missing: 'hide', pace: 'once' },
  'pre.ideas': { shows: 'Three airports to go to from here', reads: ['lists.flights', 'live.offerFlown'], shape: ['pages/fly/Before.tsx'], missing: 'hide', pace: 'press' },
  'pre.case.signedOut': { shows: "Signed out of the airline's site", reads: ['live.sessions', 'lists.at'], shape: ['reading.readingWords'], missing: 'never', pace: 'press' },
  'pre.case.blocked': { shows: "The airline's site asks something before its flights can be read", reads: ['lists.at'], shape: ['flyModel.airlineSays'], missing: 'never', pace: 'press' },
  'pre.case.unsent': { shows: "A flight's report was not seen as sent", reads: ['live.unsentReport', 'live.unsentReportFlight', 'live.unsentReportTracker', 'live.unsentReportElsewhere', 'live.unsentReportCount', 'live.unsentReportAt', 'live.unsentReportStands'], shape: ['stage/beforeCases.ts'], missing: 'never', pace: 'step' },
  'pre.case.otherplan': { shows: "The planner's latest plan is for another route", reads: ['live.offerPlan', 'live.offerPlanLook'], shape: ['flyModel.planMeta', 'flyModel.planElsewhere'], missing: 'never', pace: 'press' },
  'pre.case.unsure': { shows: 'your flight may already be booked', reads: ['live.asks', 'live.askWindow'], shape: ['stage/beforeCases.ts'], missing: 'never', pace: 'step' },
  'pre.case.jump': { shows: 'The airline has the pilot at another airport than the aircraft', reads: ['live.airlineAirport', 'live.offerFrom', 'live.jumpseat', 'live.jumpseatAt'], shape: ['jumpseat.jumpseatSays', 'jumpseat.hereRow'], missing: 'never', pace: 'press' },
  'pre.case.found': { shows: 'What was found before a flight of the airline, and the question', reads: ['live.found', 'lists.openBooking'], shape: ['stage/found.ts'], missing: 'hide', pace: 'step' },
  'pre.case.stillConnected': { shows: 'The callsign that is still connected after flying on, and when wayPoint disconnects it', reads: ['live.stillConnected', 'live.parkedDisconnect'], shape: ['stage/parkedOff.ts', 'stage/beforeCases.ts'], missing: 'never', pace: 'step' },
  'pre.recent': { shows: 'Recent flights', reads: ['live.recent'], shape: ['stage/recent.ts'], missing: { says: "Your flights file was not read." }, pace: 'step' },

  'pre.with': { shows: 'That only the flights with the airport of an event are listed, or that there is none', reads: ['lists.flights'], shape: ['stage/form.ts'], missing: 'hide', pace: 'press' },
  'pre.events': { shows: "The marks of an event at a flight's row, and the lines under a chosen flight", reads: ['events.airline', 'events.network'], shape: ['events.rowBadges', 'events.passLines'], missing: 'hide', pace: 'press' },
} as const satisfies Record<string, ValueRow>;
