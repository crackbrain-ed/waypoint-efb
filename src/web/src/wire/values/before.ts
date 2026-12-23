// Before the flight: the form, its cases, the recent flights, and the events.
import type { ValueRow } from '../rows.ts';

const PLACES = [{ source: 'AirportInfo.latitude', task: 'C4' }, { source: 'AirportInfo.longitude', task: 'C4' }] as const;

export const before = {
  'pre.hello': { shows: 'The greeting, with the name on the PC', reads: [], shape: ['stage/before.ts'], missing: { says: 'Hi, where do you want to go today?' }, pace: 'press', newInCore: [{ source: 'SetupView.callMe', task: 'C6' }], until: 'E9a' },
  'pre.how': {
    shows: 'Fly with: the airline, an own route, a free flight', reads: ['live.scenarios', 'lists.airline', 'lists.airlines'], shape: ['viewModel.switchesOf', 'flyModel.airlineName'],
    missing: { says: 'a way that is not set up is not listed' }, pace: 'press', until: 'E9a',
  },
  'pre.how.note': { shows: 'How many flights leave here, and where the airline has the pilot', reads: ['lists.flights', 'lists.cut', 'live.airlineAirport'], shape: ['flyModel.airlineSays', 'flyModel.airlineMeta'], missing: 'hide', pace: 'press', until: 'E9a' },
  'pre.flight': { shows: 'The flight: callsign, route, time', reads: ['lists.flights'], shape: ['airlineRows.ordered', 'airlineRows.matching'], missing: { says: 'Choose' }, pace: 'press', until: 'E9a' },
  'pre.flight.dist': { shows: 'The distance in a row', reads: ['airports.icao'], shape: ['stage/between.ts'], missing: 'hide', pace: 'once', newInCore: PLACES, until: 'E9a' },
  'pre.craft': { shows: 'Registration and type', reads: ['lists.fleet', 'live.offerAircraft'], shape: ['flyModel.fleetGroups', 'startFields.aircraftLabel'], missing: { says: 'Choose' }, pace: 'press', until: 'E9a' },
  'pre.craft.note': { shows: 'In the sim, or booked by someone', reads: ['live.offerAircraft', 'live.offerScan', 'lists.bookedByAnother'], shape: ['flyModel.isOf', 'flyModel.fitting'], missing: 'hide', pace: 'press', until: 'E9a' },
  'pre.dep': { shows: 'Off blocks, with Z', reads: ['lists.departs', 'live.offerDeparture'], shape: ['startFields.normaliseDeparture', 'startFields.departureFor'], missing: { says: "the airline's time or the offer's" }, pace: 'press', until: 'E9a' },
  'pre.dep.options': { shows: 'As soon as possible, or with more time to prepare', reads: ['live.now'], shape: ['stage/before.ts', 'startFields.minutesFrom', 'startFields.inWords'], missing: 'never', pace: 'snap', until: 'E9a' },
  'pre.net': { shows: 'Network', reads: ['live.scenarios'], shape: ['viewModel.isOnline', 'viewModel.switchesOf'], missing: 'never', pace: 'press', until: 'E9a' },
  'pre.from': { shows: 'From', reads: ['live.offerFrom', 'live.offerNear', 'live.offerFlown'], shape: ['flyModel.simAirport', 'flyModel.airportSays'], missing: { says: 'Choose' }, pace: 'snap', until: 'E9a' },
  'pre.to': { shows: 'To', reads: ['live.offerFlown'], page: 'the draft', shape: ['startFields.draftOf', 'flyModel.flownMatching'], missing: { says: 'Choose, or Anywhere for a free flight' }, pace: 'press', until: 'E9a' },
  'pre.call': { shows: 'Callsign', reads: ['live.offerCallsign'], page: 'the draft', shape: ['startFields.cleanCallsign', 'startFields.callsignOk'], missing: { says: 'Choose online, Not needed offline' }, pace: 'press', until: 'E9a' },
  'pre.prof': { shows: "The planner's profile of the aircraft", reads: ['profiles.listed', 'profiles.saved', 'profiles.remembered'], shape: ['useProfiles.useProfiles'], missing: { says: 'Default' }, pace: 'press', until: 'E9a' },
  'pre.set': { shows: 'What the airline has set: passengers, level, alternate', reads: ['lists.figures'], shape: ['stage/before.ts'], missing: 'hide', pace: 'press', until: 'E9a' },
  'pre.mid': { shows: 'Distance and time between the airports', reads: ['live.planFixes', 'live.planTakeOff', 'live.planLanding', 'lists.duration'], shape: ['stage/between.ts'], missing: 'hide', pace: 'once', newInCore: PLACES, until: 'E9a' },
  'pre.ideas': { shows: 'Three airports to go to from here', reads: ['lists.flights', 'live.offerFlown'], shape: ['flyModel.flownMeta'], missing: 'hide', pace: 'press', until: 'E9a' },
  'pre.case.signedOut': { shows: "Signed out of the airline's site", reads: ['live.sessions', 'lists.at'], shape: ['reading.readingWords'], missing: 'never', pace: 'press', until: 'E9b' },
  'pre.case.blocked': { shows: 'The airline has a notice to read before a booking', reads: ['lists.at'], shape: ['flyModel.airlineSays'], missing: 'never', pace: 'press', until: 'E9b' },
  'pre.case.unsent': { shows: "A flight's report was not seen as sent", reads: ['live.unsentReport', 'live.unsentReportFlight'], shape: ['StartScreen.StartScreen'], missing: 'never', pace: 'step', until: 'E9b' },
  'pre.case.otherplan': { shows: "The planner's latest plan is for another route", reads: ['live.offerPlan', 'live.offerPlanLook'], shape: ['flyModel.planMeta', 'flyModel.planElsewhere'], missing: 'never', pace: 'press', until: 'E9b' },
  'pre.case.unsure': { shows: "Can't tell if the booking was made", reads: ['live.asks', 'live.askWindow'], shape: ['usePlanAsk.usePlanAsk'], missing: 'never', pace: 'step', until: 'E9b' },
  'pre.case.jump': { shows: 'The airline has the pilot at another airport than the aircraft', reads: ['live.airlineAirport', 'live.offerFrom', 'live.jumpseat', 'live.jumpseatAt'], shape: ['jumpseat.jumpseatSays', 'jumpseat.hereRow'], missing: 'never', pace: 'press', until: 'E9b' },
  'pre.case.booked': { shows: 'A booking is open at the airline', reads: ['lists.openBooking'], shape: ['StartScreen.StartScreen'], missing: 'never', pace: 'press', until: 'E9b' },
  'pre.case.stillConnected': { shows: 'The callsign that is still connected after flying on', reads: ['live.stillConnected'], shape: ['StartScreen.StartScreen'], missing: 'never', pace: 'step', until: 'E9b' },
  'pre.recent': { shows: 'Recent flights', reads: ['live.recent'], shape: ['RecentFlights.RecentFlights'], missing: { says: "wayPoint can't read the flight file." }, pace: 'step', until: 'E9b' },

  'pre.events': { shows: "The marks of an event at a flight's row, and the lines under a chosen flight", reads: ['events.airline', 'events.network'], shape: ['events.rowBadges', 'events.passLines'], missing: 'hide', pace: 'press', until: 'E13' },
  'evt.foot': { shows: "The event above the airport's name in the foot", reads: ['events.airline', 'events.network', 'live.departureTime', 'live.landingAbout'], shape: ['stage/events.ts', 'events.passLines'], missing: { says: 'no line' }, pace: 'press', until: 'E13' },
  'evt.link': { shows: 'The link to the events, with how many', reads: ['events.airline', 'events.network'], shape: ['stage/events.ts', 'events.current', 'events.onNow'], missing: { says: 'Events' }, pace: 'press', until: 'E13' },
  'evt.airline': { shows: "The airline's list", reads: ['events.airline'], shape: ['events.startsWords', 'events.periodWords', 'EventsPanel.kindWords'], missing: { says: 'a part that is not given is left out' }, pace: 'press', until: 'E13' },
  'evt.network': { shows: "The network's list, with its sentences for none and for more elsewhere", reads: ['events.network'], shape: ['events.relevant', 'events.networkFor', 'events.servedAirports'], missing: { says: "today's sentences" }, pace: 'press', until: 'E13' },
  'evt.read': { shows: 'When each was read', reads: ['events.airlineReadAt', 'events.networkReadAt'], shape: ['events.readTime'], missing: { says: 'Not read yet.' }, pace: 'press', until: 'E13' },
  'evt.state': { shows: 'How each list stands, with its press', reads: ['events.airlineAt', 'events.networkAt', 'events.airlineLimit'], shape: ['events.eventsStates', 'events.airlineState'], missing: 'never', pace: 'press', until: 'E13' },
  'evt.globe': { shows: "The events' airports and lines on the globe, and those not on it", reads: ['events.places', 'events.airline', 'events.network'], shape: ['stage/events.ts'], missing: { says: 'listed under the globe' }, pace: 'press', until: 'E13' },
} as const satisfies Record<string, ValueRow>;
