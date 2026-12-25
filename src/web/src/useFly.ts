// Fly without its looks: which scenario is chosen, what each one holds, what is missing and what Dispatch posts.
// StartScreen.tsx draws it; another layout can be put in its place without touching this file.
import { useContext, useEffect, useRef, useState } from 'react';
import { matching, ordered, sameRow } from './airlineRows.ts';
import { airportNames } from './airports.ts';
import type { ListCalls, StartRequest } from './answer.ts';
import { barFor } from './barModel.ts';
import { PlacesContext } from './components/NavRail.tsx';
import { firstMatching, networkFor, onNow, rowBadges, servedAirports, type EventFilter, type EventsPress } from './events.ts';
import { airportSays, callsignAirline, flownMatching, isOf, simAirport, simTells } from './flyModel.ts';
import { SITE } from './oldNames.ts';
import type { FlightRow, FlownRoute, OfferedAircraft, ProfilesView, SessionSite, Snapshot } from './state.ts';
import {
  callsignOk, cleanCallsign, cleanRegistration, clock, departureFor, fieldsOf, fieldsPost, normaliseDeparture,
  registrationOk, typeOk, type AirlineDraft, type RouteBy, type RouteDraft, type PlannedDraft, type StartDraft, type Typed, type TypedEnd,
} from './startFields.ts';
import { useEvents } from './useEvents.ts';
import { useLists } from './useLists.ts';
import { DEFAULT_PROFILE, profileOf, useProfiles } from './useProfiles.ts';
import { hasPlan, isOnline, scenarioFor, switchesOf, type FlightKind, type ScenarioId } from './viewModel.ts';
import { tooEarly, useWait, type Wait } from './wait.ts';

/** Which accounts are set up, and how the plan is made, by the job of each and not by its name. */
export const accountsOf = (setup: Snapshot['setup']) => ({ airline: setup.airline === 'saved', planner: setup.simbrief === 'saved', inBrowser: !!setup.simBriefInBrowser, generates: !!setup.makePlan });

/** What Dispatch posts of the profile. A default that only stands in for a list that can't be read is not remembered. */
const profilePost = (id: string, read: ProfilesView | null) => ({
  ...(id === DEFAULT_PROFILE ? {} : { airframe: id }), ...(read?.state === 'ready' || id !== DEFAULT_PROFILE ? { keepProfile: true as const } : {}),
});

/** A text filters the routes flown before until it is an airport. */
const filterOf = (typed: TypedEnd | null) => (typed && !typed.code ? typed.text : '');

export interface FlyCalls {
  snapshot: Snapshot; lost: boolean; start: (typed: StartRequest) => Promise<void>;
  signIn: (site: SessionSite) => Promise<void>; checkSessions: () => Promise<void>; checkPlan: () => Promise<void>; lists: ListCalls;
  draft: StartDraft; change: (next: (now: StartDraft) => StartDraft) => void;
}

export function useFly({ snapshot, lost, start, signIn, checkSessions, checkPlan, lists: listCalls, draft, change }: FlyCalls) {
  const go = useContext(PlacesContext);
  const setup = snapshot.setup;
  const offer = snapshot.offer;
  const airlineSaved = setup.airline === 'saved';
  const simBriefSaved = setup.simbrief === 'saved';
  // The airline's flights are listed only while wayPoint books. Else the pilot picks the flight in vAMSYS, and Dispatch
  // needs none here.
  const reads = airlineSaved && !!snapshot.lists && !!setup.bookForMe;
  const lists = useLists(listCalls, reads, snapshot.lists?.version);
  // A list that can't be read leaves the booking to the pilot, as with the switch off.
  const cantList = reads && !lists.view?.flights.length && ['unreadable', 'noAnswer', 'noWindow', 'limited', 'notInUse'].includes(lists.view?.at ?? '');
  const listed = reads && !cantList;
  const identity = lists.view?.airline ?? snapshot.lists?.airline ?? null;
  // The pilot's choice on this page, else the last flight's scenario, else the first the setup has.
  const scenario: ScenarioId = draft.scenario ?? setup.featured as ScenarioId | null
    ?? scenarioFor(airlineSaved ? 'airline' : simBriefSaved ? 'planned' : 'free', setup.vatsim === 'saved');
  const { kind } = switchesOf(scenario);
  const airline = kind === 'airline';
  const online = isOnline(scenario);
  /** The network of each kind of flight, its own choice: the one made here, else the last flight's, else VATSIM once it is set up. */
  const netOf = (of: FlightKind): boolean => {
    const last = setup.featured ? switchesOf(setup.featured) : null;
    return of !== 'free' && (draft.nets?.[of] ?? (kind === of ? online : last?.kind === of ? last.online : setup.vatsim === 'saved'));
  };
  const planned = hasPlan(scenario);
  /** The plugins a flight of this kind needs that are switched off: what they are for is the pilot's part. */
  const out = snapshot.needs?.[scenario] ?? [];
  // Fly in front of the pilot with vAMSYS chosen, as on the last flight too: the flights come without a press. Once for each
  // time Fly is opened, never behind another window, and the core serves a reading of the last minutes again.
  const asked = useRef(false);
  useEffect(() => {
    if (!airline || !reads || lost || asked.current) return;
    const read = () => {
      if (asked.current || document.visibilityState !== 'visible' || !document.hasFocus()) return;
      asked.current = true;
      lists.chosen();
    };
    read();
    window.addEventListener('focus', read);
    return () => window.removeEventListener('focus', read);
  }, [airline, reads, lost]);
  // Whether the pilot is still signed in where wayPoint files for them.
  useEffect(() => {
    if (simBriefSaved) checkSessions().catch(() => {});
  }, []);

  // Each scenario's own part of the draft: nothing here writes into another's.
  const setAirline = (patch: Partial<AirlineDraft>) => change((now) => ({ ...now, airline: { ...now.airline, ...patch } }));
  const setPlanned = (patch: Partial<PlannedDraft>) => change((now) => ({ ...now, planned: { ...now.planned, ...patch } }));
  const setTyped = (patch: Partial<Typed>) =>
    change((now) => ({ ...now, planned: { ...now.planned, typed: { ...now.planned.typed, ...patch } } }));
  const setRoute = (patch: Partial<RouteDraft>) =>
    change((now) => (kind === 'free' ? { ...now, free: { ...now.free, ...patch } } : { ...now, planned: { ...now.planned, planId: null, ...patch } }));
  // What is being typed into From and To on the pass; null while the field shows its value.
  const [typing, setTyping] = useState<{ from: TypedEnd | null; to: TypedEnd | null }>({ from: null, to: null });
  const writeFrom = (next: TypedEnd | null) => setTyping((now) => ({ ...now, from: next }));
  const writeTo = (next: TypedEnd | null) => setTyping((now) => ({ ...now, to: next }));
  const typedAway = () => setTyping({ from: null, to: null });
  const [open, setOpen] = useState<'aircraft' | 'profile' | 'departure' | 'by' | null>(null);

  // The airline's flight, its aircraft and when it departs.
  // While another one is typed on the pass, none is.
  const row = airline && !typing.to ? lists.view?.flights.find((f) => sameRow(f, draft.airline.row)) ?? null : null;
  const fleet = row && lists.view?.fleet && sameRow(lists.view.fleet.flight, row) ? lists.view.fleet : null;
  const lastFlown = offer?.lastFlown ?? null;
  // A reading the core told of, before it stopped answering.
  const unknown = lost || lists.unanswered;
  const asking = row && sameRow(lists.aircraftAsked?.row, row) ? lists.aircraftAsked : null;
  const fleetReads = asking ? !asking.problem : fleet?.at === 'reading' && !unknown;
  const fleetRefused = asking?.problem ?? null;
  const fleetEntry = fleet?.aircraft.find((a) => a.registration === (draft.airline.fleet ?? lastFlown) && !a.bookedByAnother) ?? null;

  // SimBrief's flight: the plan already made when it is used, else the sim's aircraft or a SimBrief airframe.
  const madePlan = kind === 'planned' && simBriefSaved ? offer?.plan ?? null : null;
  const { planId, planFor } = draft.planned;
  // Read again: SimBrief's newer plan takes the place of the one in use when it is the same flight. Another flight is said, and
  // nothing starts before the pilot has chosen.
  const plan = madePlan && planId && (madePlan.id === planId || (madePlan.from === planFor?.from && madePlan.to === planFor.to)) ? madePlan : null;
  const otherFlight = !!madePlan && !!planId && !plan;
  const airframe = offer?.airframes?.find((a) => a.id === draft.planned.airframe) ?? null;
  const own = draft.planned.typed;
  const untouched = !own.pick && own.registration === null && !own.another;
  const lastEntry = offer?.aircraft.find((a) => a.registration === lastFlown) ?? null;
  // The airline the callsign names. The last aircraft is not chosen for the pilot when it is known to be another airline's.
  const callsignOf = callsignAirline(own.callsign ?? offer?.callsign ?? '');
  const misfit = (a: OfferedAircraft) => isOf(a, callsignOf) === false;
  const typed: Typed = !untouched ? own
    : airframe?.registration ? { ...own, another: true, registration: airframe.registration }
      : lastEntry && !misfit(lastEntry) ? { ...own, pick: lastEntry } : own;
  const fields = fieldsOf(offer, typed, lastEntry && misfit(lastEntry) ? lastEntry.registration : null);
  const typedType = airframe ? airframe.aircraftType ?? '' : draft.planned.simType ?? fields.type;
  // The plan names its aircraft. One it names only half is the pilot's to pick.
  const planRegistration = plan?.registration ? cleanRegistration(plan.registration) : '';
  const planType = plan?.aircraftIcao ?? (planRegistration ? offer?.rememberedTypes[planRegistration] : null) ?? '';
  const byPlan = registrationOk(planRegistration) && typeOk(planType);

  const route: RouteDraft = kind === 'free' ? draft.free : draft.planned;
  // The last landing is never offered while the sim says where the aircraft is.
  const offered = offer?.from?.source === 'lastFlight' && simTells(snapshot) ? null : offer?.from ?? null;
  const listFrom = lists.view?.from ?? null;
  /** A booking open in vAMSYS when the flights were read: each of them would be an additional one, which wayPoint never makes. */
  const openBooking = (airline && listed && lists.view?.open) || null;
  /** The code the flights listed leave from; with an open booking that is not where the pilot was read last. */
  const leaves = openBooking ? openBooking.listCode ?? listFrom : listFrom;
  const rowFrom = row ? row.from ?? fleet?.from ?? null : null;
  const airport = airline ? snapshot.airlineAirport ?? null : null;
  const from = airline ? (openBooking ? row?.from ?? leaves : row ? rowFrom ?? listFrom : listed ? listFrom ?? airport?.icao : null) ?? '' : plan ? plan.from : typing.from ? typing.from.code ?? '' : route.from ?? offered?.icao ?? '';
  const to = airline ? row?.to ?? '' : plan ? plan.to : typing.to ? typing.to.code ?? '' : route.to;
  const registration = airline ? fleetEntry?.registration ?? '' : kind === 'free' ? '' : byPlan ? planRegistration : fields.registration;
  const type = byPlan ? planType : typedType;
  // Said quietly, and nothing is held back: the pilot's pick stands.
  const picked = kind === 'planned' && !plan ? offer?.aircraft.find((a) => a.registration === registration) : undefined;
  const otherAirline = picked && misfit(picked) ? `This livery is ${picked.airlineCode}’s. Your callsign is ${callsignOf}’s.` : null;
  const callsign = airline ? row?.callsign ?? '' : kind === 'free' ? '' : plan ? cleanCallsign(plan.callsign ?? '') : fields.callsign;
  const departureAt = departureFor(row?.scheduledAt ?? null, snapshot.now);
  const departure = airline ? draft.airline.departure ?? clock(departureAt) : plan?.departs ? clock(plan.departs) : fields.departure;
  const hhmm = normaliseDeparture(departure);
  // Where From and To come from, in words: each value says it on the pass.
  const stands = offered?.source === 'sim' ? 'where your aircraft stands' : 'where you landed last';
  const says: Record<RouteBy, string> = { typed: 'typed by you', flown: 'from a flight before', event: 'from the event you picked', kept: 'from the flight you cancelled', offered: stands };
  const fromSays = openBooking ? 'from the list in vAMSYS' : airline && (!listed || (!row && !listFrom)) ? (airport ? airportSays(airport.at) : null) : airline ? `where ${identity?.name ?? 'your airline'} has you` : plan ? 'from your plan' : from === '' ? null
    : says[typing.from ? 'typed' : route.from === null ? 'offered' : route.fromBy ?? 'typed'];
  const toSays = airline ? (row ? 'from the flight you picked' : null) : plan ? 'from your plan' : to === '' ? null : says[typing.to ? 'typed' : route.toBy ?? 'typed'];
  // The airline has the pilot at one airport, MSFS at another: said only while the sim says where the aircraft really is.
  const simAt = simAirport(snapshot);
  const simElsewhere = (code: string | null) => (airline && simAt && code && code.length === 4 && simAt !== code ? simAt : null);
  const chosen = airline ? !listed || !!row : kind === 'free' ? from.length === 4 : !!plan || to.length === 4;

  // What this scenario lacks in the setup: its one row is then all the list shows.
  const lacks: 'airline' | 'planner' | 'network' | null = airline && !airlineSaved ? 'airline' : planned && !simBriefSaved ? 'planner'
    : online && setup.vatsim !== 'saved' ? 'network' : null;

  // What SimBrief is given as the type: its default, one of its profiles, or an airframe the pilot saved there.
  const aircraftKey = `${type} ${registration}`;
  const profiles = useProfiles(listCalls, kind === 'planned' && simBriefSaved && !plan && !otherFlight && typeOk(type) && registrationOk(registration), type, registration);
  const pickedProfile = draft.planned.profile?.of === aircraftKey ? draft.planned.profile.id : null;
  const pickedFrame = airframe && !byPlan ? airframe.id : null;
  const profileId = profileOf(profiles.view, pickedProfile, pickedFrame);
  const profileName = profileId === DEFAULT_PROFILE ? 'Default'
    : [...(profiles.view?.listed ?? []), ...(profiles.view?.saved ?? [])].find((p) => p.id === profileId)?.name ?? airframe?.name ?? 'Profile not read';
  const pickProfile = (id: string) => {
    setPlanned({ profile: { of: aircraftKey, id } });
    setOpen(null);
  };

  // The one thing missing, in words; its slot on the pass is the target.
  const missingSlot: 'to' | 'from' | 'aircraft' | 'departure' | 'by' | null =
    otherFlight ? null : airline ? (!listed ? null : !row ? 'to' : from.length < 4 ? null : !registration ? 'aircraft' : hhmm === null ? 'departure' : null)
      : from.length < 4 ? 'from'
        : kind === 'free' ? null
          : to.length < 4 ? 'to'
            : !registrationOk(registration) || (!airframe && !typeOk(type)) ? 'aircraft'
              : !callsignOk(callsign) ? 'by'
                : hhmm === null ? 'departure' : null;
  const missingWords: Record<NonNullable<typeof missingSlot>, string> = {
    to: airline ? 'a flight from the list' : 'where to', from: 'where from',
    aircraft: !airline && registrationOk(registration) ? 'the SimBrief type' : 'the aircraft',
    departure: 'the departure time', by: 'a callsign of 2 to 7 letters or digits',
  };
  const same = kind === 'planned' && from !== '' && from === to ? 'From and To are the same airport. SimBrief needs two.' : null;
  const waitingFrom = airline && row && from.length < 4 ? "Waiting for the flight's departure airport." : null;
  const needs = lacks && { airline: "Add your airline's site in Settings, Plugins.", planner: 'Add your SimBrief name in Settings, Plugins.', network: 'Add your VATSIM ID in Settings, Plugins.' }[lacks];
  const sites: (SessionSite | false | undefined)[] = [
    airline ? listed && SITE.airline : planned && setup.makePlan && SITE.planner,
    online && setup.fileForMe && SITE.network,
  ];
  const signedOut = sites.find((s): s is SessionSite => !!s && snapshot.sessions?.[s] === 'signedOut') ?? null;
  const bar = barFor({
    scenario, from, to, registration, callsign, books: airline && listed, plans: !out.includes(SITE.planner) && (airline ? listed : !!setup.makePlan), apps: null,
    missing: openBooking ? 'You have an open booking in vAMSYS, so wayPoint books no other flight.' : otherFlight ? "SimBrief's latest plan is for another flight. Choose on its card." : same ?? (missingSlot ? `One thing missing: ${missingWords[missingSlot]}` : waitingFrom), setup: needs, signedOut,
  });

  const [busy, setBusy] = useState(false);
  const sending = useRef(false);
  const [refusal, setRefusal] = useState<string | null>(null);
  const [planEarly, setPlanEarly] = useState<Wait | null>(null);
  const disabled = !bar.ready || busy || lost;

  const post = (read: ProfilesView | null): StartRequest => {
    const base = { scenario, from, to };
    if (!planned) return base;
    if (airline && !listed) return base;
    if (airline) {
      return {
        ...base, registration, row: { callsign: row!.callsign, departs: row!.departs },
        // The instant shown is the one posted; a typed time is the pilot's own.
        ...(draft.airline.departure === null ? { departureAt } : { departureTime: hhmm! }),
      };
    }
    return {
      ...base, ...fieldsPost({ ...fields, registration, callsign, departure }, false), aircraftType: type || undefined,
      ...(plan ? { planId: plan.id } : profilePost(profileOf(read, pickedProfile, pickedFrame), read)),
    };
  };
  const send = async () => {
    // A second press while one is under way says nothing.
    if (disabled || sending.current) return;
    sending.current = true;
    setBusy(true);
    setRefusal(null);
    setOpen(null);
    try {
      await start(post(profiles.reading ? await profiles.settled() : profiles.view));
    } catch (e) {
      setRefusal((e as Error).message);
    }
    sending.current = false;
    setBusy(false);
  };
  const sign = (at: SessionSite) => {
    setRefusal(null);
    signIn(at).catch((e: Error) => setRefusal(e.message));
  };
  /** A press of the page beside the form: why it was refused stands where a refused Dispatch does. */
  const tell = (asked: Promise<void>) => {
    setRefusal(null);
    asked.catch((e: Error) => setRefusal(e.message));
  };
  const openAirline = () => {
    setRefusal(null);
    listCalls.open?.().catch((e: Error) => setRefusal(e.message));
  };
  const typeFrom = (code: string) => {
    setRoute({ from: code, fromBy: 'typed' });
    writeFrom(null);
  };
  const typeTo = (code: string) => {
    setRoute({ to: code, toBy: 'typed' });
    writeTo(null);
  };
  const standsAgain = () => {
    setRoute({ from: null });
    writeFrom(null);
  };
  const swap = () => {
    setRoute({ from: to, to: from, fromBy: typing.to ? 'typed' : route.toBy ?? 'typed', toBy: typing.from ? 'typed' : route.from === null ? 'offered' : route.fromBy ?? 'typed' });
    typedAway();
  };
  /** An event's airport as where to fly to with SimBrief; `start` is where the airline has the pilot. */
  const flyToEvent = (to: string, start?: string | null) => {
    setPlanned({ to, toBy: 'event', planId: null, ...(start ? { from: start === offered?.icao ? null : start, fromBy: 'event' as const } : {}) });
    typedAway();
  };
  const usePlan = (on: boolean) => {
    setPlanned({ planId: on ? madePlan!.id : null, planFor: on ? { from: madePlan!.from, to: madePlan!.to } : null });
    typedAway();
    setOpen(null);
    setRefusal(null);
  };

  // The picks.
  const pickScenario = (next: ScenarioId) => {
    const of = switchesOf(next);
    change((now) => ({ ...now, scenario: next, ...(of.kind === 'free' ? {} : { nets: { ...now.nets, [of.kind]: of.online } }) }));
    setOpen(null);
    setRefusal(null);
    typedAway();
    if (of.kind === 'airline' && reads) {
      asked.current = true;
      lists.chosen();
    }
  };
  const pickAirline = (f: FlightRow) => {
    setAirline({ row: { to: f.to, callsign: f.callsign, departs: f.departs }, fleet: null });
    typedAway();
    setRefusal(null);
    // The aircraft stand on the form of an additional booking: not opened.
    if (!openBooking) lists.aircraft(f);
  };
  const dropAirline = () => {
    setAirline({ row: null, fleet: null });
    typedAway();
  };
  const pickFlown = (r: FlownRoute) => {
    setRoute({ from: r.from === offered?.icao ? null : r.from, to: r.to, fromBy: 'flown', toBy: 'flown' });
    typedAway();
    setRefusal(null);
  };
  const openAircraft = () => {
    const next = open === 'aircraft' ? null : 'aircraft';
    setOpen(next);
    // Not read yet, after a cancel for one: this press reads it.
    if (next && airline && row && !fleet && !openBooking) lists.aircraft(row);
  };

  const wrong = refusal ?? (airline ? lists.problem ?? fleetRefused : null);

  // Events: the airline's own and VATSIM's, matched against the airports the airline serves.
  const { view: events, limited: eventsLimited, failed: eventsFailed, retrying: eventsRetrying, again: eventsAgain } = useEvents(listCalls.events, true, snapshot.lists?.version);
  const [eventFilter, setEventFilter] = useState<EventFilter | null>(null);
  const [eventAirport, setEventAirport] = useState<string | null>(null);
  const [eventsOpen, setEventsOpen] = useState(false);
  const [allEvents, setAllEvents] = useState(false);
  // Why the last press on either source read nothing, and whether VATSIM's is under way.
  const [eventsRefused, setEventsRefused] = useState<{ airline: string | null; network: string | null }>({ airline: null, network: null });
  const [networkReading, setNetworkReading] = useState(false);
  const [eventsEarly, setEventsEarly] = useState<{ airline: Wait | null; network: Wait | null }>({ airline: null, network: null });
  const refuse = (of: 'airline' | 'network', e: Error | null) => {
    const wait = tooEarly(e);
    if (wait) setEventsEarly((now) => ({ ...now, [of]: wait }));
    setEventsRefused((now) => ({ ...now, [of]: wait ? null : e?.message ?? null }));
  };
  const readEvents = (again: boolean) => {
    refuse('airline', null);
    // Read because the panel opened: where the reading stands says enough.
    listCalls.readEvents?.(again).catch((e: Error) => { if (again) refuse('airline', e); }).then(eventsAgain);
  };
  const readNetworkEvents = () => {
    if (networkReading) return;
    refuse('network', null);
    setNetworkReading(true);
    listCalls.readNetworkEvents?.().catch((e: Error) => refuse('network', e)).then(() => {
      setNetworkReading(false);
      eventsAgain();
    });
  };
  const openEvents = () => {
    setEventsOpen(true);
    refuse('network', null);
    if (reads) readEvents(false);
  };
  const vamsysIn = snapshot.sessions?.vamsys === 'signedIn';
  // Signed in from the panel: the events are read without another press.
  useEffect(() => { if (vamsysIn && eventsOpen && reads) readEvents(false); }, [vamsysIn]);
  const pressEvents = (press: EventsPress) => {
    const refused = (e: Error) => refuse('airline', e);
    if (press === 'connect') go('settings', { plugin: 'vamsys' });
    else if (press === 'flows') go('flows');
    else if (press === 'signIn') signIn('vamsys').catch(refused);
    else if (press === 'open') listCalls.open?.().catch(refused);
    else if (press === 'window') lists.show();
    else readEvents(true);
  };
  const waits = {
    flights: useWait(...lists.waits), profiles: useWait(...profiles.waits), plan: useWait(planEarly),
    airline: useWait(eventsEarly.airline, eventsLimited), network: useWait(eventsEarly.network),
  };
  const served = servedAirports(lists.view?.flights ?? [], leaves, offer?.flown ?? [], offer?.plan ?? null);
  const badgesOf = (f: FlightRow) => rowBadges(f.from ?? leaves, f.to, f.scheduledAt ?? snapshot.now, events, online, served);
  const ownEvents = events?.airline.events ?? [];
  const netEvents = online ? networkFor(events, served, false) : [];
  const chips: [EventFilter, string][] = [
    ...(ownEvents.some((e) => e.kind === 'focus') ? [['focus', 'Focus'] as [EventFilter, string]] : []),
    ...(ownEvents.some((e) => e.kind === 'event' || e.kind === 'tour') ? [['events', 'Events'] as [EventFilter, string]] : []),
    ...(ownEvents.some((e) => e.kind === 'focus') && ownEvents.some((e) => e.kind !== 'focus') ? [['both', 'Event + focus'] as [EventFilter, string]] : []),
    ...(netEvents.length > 0 ? [['now', 'Events now'] as [EventFilter, string]] : []),
  ];
  // Flights and routes by airport: its code, and the name, city and country it has.
  const placeOf = (code: string) => {
    const a = airportNames.get(code);
    return a ? [a.name, a.city, a.country, a.iata].filter((v): v is string => !!v) : [];
  };
  const flights = firstMatching(matching(ordered(lists.view?.flights ?? []), typing.to?.text ?? '', placeOf)
    .filter((f) => !eventAirport || f.to === eventAirport || (f.from ?? leaves) === eventAirport), badgesOf, eventFilter);
  // Asked for and not answered at all, or no longer: nothing is known to be read.
  const held = lists.view?.at ?? (airlineSaved && !lists.problem ? 'reading' : 'none');
  const silent = held === 'reading' && unknown;
  const at = silent ? 'none' : held;
  const airlineOut = listed && snapshot.sessions?.vamsys === 'signedOut' || (listed && at === 'signedOut');
  /** An airport pressed in the panel: the airline's flights to and from it, else where the pilot's own route goes. Null: nothing to choose with it. */
  // Nothing ever said where the airline has the pilot.
  const unread = !listFrom && !airport && !lists.view?.readAt;
  const pickEventAirport = airline ? (listed && !lacks && !airlineOut ? setEventAirport : null)
    : lacks ? null : (code: string | null) => {
      if (!code) return;
      if (kind === 'planned') flyToEvent(code);
      else {
        setRoute({ to: code, toBy: 'event' });
        typedAway();
      }
    };
  const flown = flownMatching(offer?.flown ?? [], { from: filterOf(typing.from), to: filterOf(typing.to) }, placeOf);
  return {
    go, lost, setup, accounts: accountsOf(setup), offer, scenario, kind, airline, online, planned, netOf, lacks, identity, lists, listFrom, openBooking, leaves, at, off: at === 'notInUse' ? lists.view?.off ?? null : null, airlineOut,
    silent, row, rowFrom, fleet, fleetReads, fleetRefused, fleetEntry, lastFlown, madePlan, plan, otherFlight: otherFlight ? { before: planFor ?? null } : null, airframe, typed, fields, typedType, byPlan, profiles, profileId, profileName, pickProfile, callsignOf, otherAirline,
    from, to, fromSays, toSays, offered, stands, same, simElsewhere, registration, type, callsign, departureAt, departure, hhmm, chosen,
    missingSlot, bar, signedOut, disabled, busy, send, sign, tell, wrong, typing, writeFrom, writeTo, open, setOpen,
    listed, cantList, out, airport, openAirline, waits,
    checkPlan: () => {
      setRefusal(null);
      setPlanEarly(null);
      checkPlan().catch((e: Error) => {
        const wait = tooEarly(e);
        if (wait) setPlanEarly(wait);
        else setRefusal(e.message);
      });
    },
    setAirline, setPlanned, setTyped, typeFrom, typeTo, standsAgain, swap, usePlan, pickScenario, pickAirline, dropAirline, pickFlown, openAircraft,
    events, eventFilter, setEventFilter, eventAirport, setEventAirport, eventsOpen, setEventsOpen, allEvents, setAllEvents,
    eventsFailed, eventsRetrying, eventsAgain, eventsRefused, networkReading, readNetworkEvents, openEvents, pressEvents, pickEventAirport, vamsysIn, reads, airlineSaved,
    eventsOn: onNow(events, served), flyToEvent, unread, served, badgesOf, chips, flights, flown,
  };
}
export type Fly = ReturnType<typeof useFly>;
