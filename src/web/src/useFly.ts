// Fly without its looks: which scenario is chosen, what each one holds, what is missing and what Dispatch posts.
// The pages draw it (pages/fly/useBefore.ts); another layout can be put in its place without touching this file.
import { useContext, useEffect, useMemo, useRef, useState } from 'react';
import { matching, ordered, sameRow, type Key } from './airlineRows.ts';
import { airportNames } from './airports.ts';
import type { ListCalls, StartRequest } from './answer.ts';
import { barFor } from './barModel.ts';
import { PlacesContext } from './places.ts';
import { current, firstMatching, networkFor, onNow, rowBadges, servedAirports, type EventFilter, type EventsPress } from './events.ts';
import { fillIn, leavesOf, matchOf, blank, stillOf, wantedOf, type Seen } from './fillIn.ts';
import { airlineFrom, callsignAirline, isOf, listedBy, simAirport, simNear, simTells } from './flyModel.ts';
import { SITE } from './oldNames.ts';
import type { FlightRow, OfferedAircraft, ProfilesView, SessionSite, Snapshot } from './state.ts';
import {
  callsignOk, cleanCallsign, cleanRegistration, clock, fieldsOf, fieldsPost, HOUR, networkOn, normaliseDeparture,
  registrationOk, scenarioOf, soonest, typeOk, type AirlineDraft, type RouteBy, type RouteDraft, type PlannedDraft, type StartDraft, type Typed, type TypedEnd,
} from './startFields.ts';
import { useEventsReads } from './useEventsReads.ts';
import { useLists } from './useLists.ts';
import { DEFAULT_PROFILE, profileOf, useProfiles } from './useProfiles.ts';
import { hasPlan, isOnline, scenarioFor, switchesOf, type FlightKind, type ScenarioId } from './viewModel.ts';
import { tooEarly, useWait, type Wait } from './wait.ts';

/** Which accounts are set up, and how the plan is made, by the job of each and not by its name. */
export const accountsOf = (setup: Snapshot['setup']) => ({ airline: setup.airline === 'saved', planner: setup.simbrief === 'saved', network: setup.vatsim === 'saved', inBrowser: !!setup.simBriefInBrowser, generates: !!setup.makePlan });

/** What Dispatch posts of the profile. A default that only stands in for a list that can't be read is not remembered. */
const profilePost = (id: string, read: ProfilesView | null) => ({
  ...(id === DEFAULT_PROFILE ? {} : { airframe: id }), ...(read?.state === 'ready' || id !== DEFAULT_PROFILE ? { keepProfile: true as const } : {}),
});

export interface FlyCalls {
  snapshot: Snapshot; lost: boolean; start: (typed: StartRequest) => Promise<void>;
  signIn: (site: SessionSite) => Promise<void>; checkSessions: () => Promise<void>; checkPlan: () => Promise<void>; lists: ListCalls;
  draft: StartDraft; change: (next: (now: StartDraft) => StartDraft) => void;
}

/** Nothing is read by itself behind another window. */
const inFront = () => document.visibilityState === 'visible' && document.hasFocus();

export function useFly({ snapshot, lost, start, signIn, checkSessions, checkPlan, lists: listCalls, draft: given, change }: FlyCalls) {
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
  const scenario = scenarioOf(given, setup);
  const { kind } = switchesOf(scenario);
  const airline = kind === 'airline';
  const online = isOnline(scenario);
  const netOf = (of: FlightKind): boolean => networkOn(given, setup, of);
  const planned = hasPlan(scenario);
  // The last landing is never offered while the sim says where the aircraft is.
  const offered = offer?.from?.source === 'lastFlight' && simTells(snapshot) ? null : offer?.from ?? null;
  const [eventAirport, setEventAirport] = useState<string | null>(null);
  // What wayPoint fills in is only shown: it follows what the core says until the pilot changes something or presses Dispatch. Then the form holds it.
  const suggested = wantedOf(snapshot.suggestion), wanted = blank(given) && !eventAirport ? suggested : null, filled = useRef<{ route: string; airline: string | null; row: Key } | null>(null);
  const wantedRoute = wanted && `${wanted.from} ${wanted.to}`, was = filled.current;
  const whose = listedBy(lists.view, identity), stays = was?.route === wantedRoute && (!whose || was?.airline === whose);
  const match = wanted && airline && listed ? matchOf(wanted, lists.view, snapshot.now, stays ? was!.row : null) : null;
  if (match?.row) filled.current = { route: wantedRoute!, airline: whose ?? (stays ? was!.airline : null), row: match.row };
  // The flight in the box, the pilot's or the one filled in, whatever list comes behind it.
  const seen = useRef<Seen | null>(null), key: Key | null = !airline ? null : given.airline.row ?? match?.row ?? (match && stays ? was!.row : null);
  const had = match?.row ? null : [seen.current, given.airline.seen].find((s) => sameRow(s?.row, key)), still = stillOf(key, had, lists.view, whose);
  if (still.at === 'listed') seen.current = { row: { ...still.row, from: still.row.from ?? leavesOf(lists.view) }, airline: whose ?? had?.airline ?? null };
  const draft = wanted ? fillIn(given, kind, wanted, still.row, offered?.icao ?? null) : given;
  /** The plugins a flight of this kind needs that are switched off: what they are for is the pilot's part. */
  const out = snapshot.needs?.[scenario] ?? [];
  // Fly in front of the pilot with vAMSYS chosen, as on the last flight too: the flights come without a press. Once for each
  // time Fly is opened, never behind another window, and the core serves the list it holds while that is young.
  const asked = useRef(false);
  useEffect(() => {
    if (!airline || !reads || lost || asked.current) return;
    const read = () => {
      if (asked.current || !inFront()) return;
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

  /** Every change of the flight begins with what is shown. From then on nothing is filled in any more. */
  const edit = (next: (now: StartDraft) => StartDraft) => change((now) => next(blank(now) ? { ...now, [kind]: { ...draft[kind], ...(airline && { seen: seen.current }) } } : now));
  /** What is shown stands as the pilot's own from now on. A flight that is gone was said, and goes. */
  const hold = () => { if (blank(given)) edit((now) => now); else if (gone) setAirline({ row: null, fleet: null }); };
  // Each scenario's own part of the draft: nothing here writes into another's.
  const setAirline = (patch: Partial<AirlineDraft>) => edit((now) => ({ ...now, airline: { ...now.airline, ...patch } }));
  const setPlanned = (patch: Partial<PlannedDraft>) => edit((now) => ({ ...now, planned: { ...now.planned, ...patch } }));
  const setTyped = (patch: Partial<Typed>) =>
    edit((now) => ({ ...now, planned: { ...now.planned, typed: { ...now.planned.typed, ...patch } } }));
  const setRoute = (patch: Partial<RouteDraft>) =>
    edit((now) => (kind === 'free' ? { ...now, free: { ...now.free, ...patch } } : { ...now, planned: { ...now.planned, planId: null, ...patch } }));
  // What is being typed into From and To on the pass; null while the field shows its value.
  const [typing, setTyping] = useState<{ from: TypedEnd | null; to: TypedEnd | null }>({ from: null, to: null });
  const writeFrom = (next: TypedEnd | null) => setTyping((now) => ({ ...now, from: next }));
  const writeTo = (next: TypedEnd | null) => setTyping((now) => ({ ...now, to: next }));
  const typedAway = () => setTyping({ from: null, to: null });
  const [open, setOpen] = useState<'aircraft' | 'profile' | 'departure' | 'by' | null>(null);

  // The airline's flight, its aircraft and when it departs.
  // While another one is typed on the pass, none is.
  const row = typing.to ? null : still.row, gone = still.at === 'gone' && !typing.to ? key : null;
  /** The list that is there can't be asked for its aircraft. */
  const offList = !!row && still.at === 'stays';
  const fleet = row && !offList && lists.view?.fleet && sameRow(lists.view.fleet.flight, row) ? lists.view.fleet : null;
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
  const listFrom = lists.view?.from ?? null;
  /** A booking open in vAMSYS when the flights were read: each of them would be an additional one, which wayPoint never makes. */
  const openBooking = (airline && listed && lists.view?.open) || null;
  const leaves = openBooking ? leavesOf(lists.view) : listFrom;
  /** Where the pilot is as wayPoint knows it. The airline's list may leave from another airport, which never takes its place. */
  const here = snapshot.suggestion?.kind === 'booking' || (listFrom && simNear(snapshot).includes(listFrom)) ? null : snapshot.suggestion?.from ?? null;
  const rowFrom = row ? row.from ?? fleet?.from ?? null : null;
  const airport = airline ? snapshot.airlineAirport ?? null : null;
  const from = airline ? (openBooking ? row?.from ?? leaves : row ? rowFrom ?? listFrom : listed ? here ?? listFrom ?? airport?.icao : null) ?? '' : plan ? plan.from : typing.from ? typing.from.code ?? '' : route.from ?? offered?.icao ?? '';
  /** The way that would be filled in, while the airline's list has no flight to take for it. */
  const noFlight = airline && (cantList || match?.at === 'unread' || match?.at === 'otherDay');
  const way = gone ? { from, to: gone.to } : wanted && !row && noFlight && !openBooking && (cantList ? listFrom ?? wanted.from : from) === wanted.from ? { from: wanted.from, to: wanted.to } : null;
  /** What can be said of the flight that is filled in, or that the airline's whole list of today lacks the way back. unbooked: that no booking is open was read. */
  const fills = !!wanted && !typing.to && !openBooking, onward = snapshot.suggestion?.kind === 'plannedAirport', shown = airline ? !!row : draft !== given && !plan;
  const back = fills && (onward ? airline && shown : shown || match?.at === 'notListed') ? { at: onward ? 'onward' as const : shown ? 'filled' as const : 'notListed' as const, to: wanted!.to, airline: shown ? filled.current?.airline ?? null : whose, unbooked: snapshot.suggestion!.bookings === 'notOpen' } : null;
  const to = airline ? row?.to ?? '' : plan ? plan.to : typing.to ? typing.to.code ?? '' : route.to;
  const registration = airline ? fleetEntry?.registration ?? '' : kind === 'free' ? '' : byPlan ? planRegistration : fields.registration;
  const type = byPlan ? planType : typedType;
  // Said quietly, and nothing is held back: the pilot's pick stands.
  const picked = kind === 'planned' && !plan ? offer?.aircraft.find((a) => a.registration === registration) : undefined;
  const otherAirline = picked && misfit(picked) ? `This livery is ${picked.airlineCode}’s. Your callsign is ${callsignOf}’s.` : null;
  const callsign = airline ? row?.callsign ?? '' : kind === 'free' ? '' : plan ? cleanCallsign(plan.callsign ?? '') : fields.callsign;
  // The time the pilot chose for a flight of the airline. Without one, or once it is an hour gone, it is company time, which moves on with the clock.
  const kept = airline ? draft.airline.departure : null, time = kept && Date.parse(snapshot.now) - Date.parse(kept.at) <= HOUR ? kept : null, departureAt = time?.at ?? soonest(snapshot.now);
  const departure = airline ? clock(departureAt) : plan?.departs ? clock(plan.departs) : fields.departure;
  const hhmm = normaliseDeparture(departure);
  // Where From and To come from, in words: each value says it on the pass.
  const stands = offered?.source === 'sim' ? 'where your aircraft stands' : 'where you landed last';
  const says: Record<RouteBy, string | null> = { typed: 'typed by you', flown: 'from a flight before', event: 'from the event you chose', idea: 'from Fly next in the Logbook', kept: 'from the flight you cancelled', offered: stands, suggested: null };
  const fromSays = openBooking ? 'from the list in vAMSYS' : airline ? airlineFrom(identity?.name ?? 'your airline', listed && !lists.view?.kept && !!(row || listFrom), lists.view?.kept ? listFrom : null, airport) : plan ? 'from your plan' : from === '' ? null
    : says[typing.from ? 'typed' : route.from === null ? 'offered' : route.fromBy ?? 'typed'];
  const toSays = airline ? (row ? 'from the flight you chose' : null) : plan ? 'from your plan' : to === '' ? null : says[typing.to ? 'typed' : route.toBy ?? 'typed'];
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
    departure: 'the off-blocks time', by: 'a callsign of 2 to 7 letters or digits',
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
    missing: otherFlight ? "SimBrief's latest plan is for another flight. Choose on its card." : same ?? (missingSlot ? `One thing missing: ${missingWords[missingSlot]}` : waitingFrom), setup: needs, signedOut,
  });

  const [busy, setBusy] = useState(false);
  const sending = useRef(false);
  const [refusal, setRefusal] = useState<string | null>(null);
  const [planEarly, setPlanEarly] = useState<Wait | null>(null);
  const disabled = !bar.ready || busy || lost;

  const post = (read: ProfilesView | null): StartRequest => {
    const base = { scenario, from, to, ...(airline && { asks: true }) };
    if (!planned) return base;
    if (airline && !listed) return base;
    if (airline) {
      return {
        ...base, registration, row: { callsign: row!.callsign, departs: row!.departs },
        // Only a time the pilot chose is posted, with its day.
        ...(time ? { departureAt: time.at } : { soon: true as const }),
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
    if (draft !== given) hold();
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
    setAirline({ row: { to: f.to, callsign: f.callsign, departs: f.departs }, seen: { row: { ...f, from: f.from ?? leaves }, airline: whose }, fleet: null, ...(time?.listed && { departure: null }) });
    typedAway();
    setRefusal(null);
    // The aircraft stand on the form of an additional booking: not opened.
    if (!openBooking && lists.view?.flights.some((r) => sameRow(r, f))) lists.aircraft(f);
  };
  const dropAirline = () => {
    setAirline({ row: null, fleet: null });
    typedAway();
  };
  /** Where to, from a route flown before. From stays as the pilot has it. */
  const pickFlown = (to: string) => {
    setRoute({ to, toBy: 'flown' });
    writeTo(null);
    setRefusal(null);
  };
  const openAircraft = () => {
    const next = open === 'aircraft' ? null : 'aircraft';
    setOpen(next);
    // Not read yet, after a cancel for one: this press reads it.
    if (next && airline && row && !fleet && !openBooking) lists.aircraft(row);
  };

  /** Where that reading did not come, it is read once the box of the aircraft is opened: that is the pilot's press. */
  const openCraft = () => { if (row && !offList && !fleet && !asking && sameRow(row, filled.current?.row)) lists.aircraft(row); };

  const wrong = refusal ?? (airline ? lists.problem ?? fleetRefused : null);

  // Events: the airline's own and VATSIM's, matched against the airports the airline serves.
  const reading = useEventsReads(listCalls, snapshot.lists?.version), { view: told, refuse, readAirline: readEvents } = reading;
  // One that is over by now marks nothing, whatever the airline's page still lists.
  const events = useMemo(() => told && { ...told, airline: { ...told.airline, events: current(told.airline.events, told.now) } }, [told]);
  const [eventFilter, setEventFilter] = useState<EventFilter | null>(null);
  const [eventsOpen, setEventsOpen] = useState(false);
  const [allEvents, setAllEvents] = useState(false);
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
    else if (press === 'notices') lists.notices();
    else readEvents(true);
  };
  const waits = {
    flights: useWait(...lists.waits), profiles: useWait(...profiles.waits), plan: useWait(planEarly),
    ...reading.waits,
  };
  const served = servedAirports(lists.view?.flights ?? [], leaves, offer?.flown ?? [], offer?.plan ?? null);
  // By the time each would be booked for: the airline's own that was chosen goes with its row.
  const badgesOf = (f: FlightRow) => rowBadges(f.from ?? leaves, f.to, time?.listed && !sameRow(f, row) ? soonest(snapshot.now) : departureAt, events, online, served);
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
  // Only the core says that it reads. Until it told what it holds the page waits, and says nothing of a reading.
  const held = lists.view?.at ?? (snapshot.lists?.at === 'reading' ? 'reading' : 'none');
  const waiting = !lists.view && airlineSaved && !lists.problem && held !== 'reading';
  // Asked for and not answered at all, or no longer: nothing is known to be read.
  const silent = (held === 'reading' || waiting) && unknown;
  const at = silent ? 'none' : held;
  const airlineOut = listed && snapshot.sessions?.vamsys === 'signedOut' || (listed && at === 'signedOut');
  // The aircraft of the flight that was filled in come without a press, as they do once a flight is chosen: once for each flight, from a
  // list that was read, and only while the airline's site asks nothing of the pilot.
  const free = lists.answered && at === 'ready' && !lists.view?.kept && !lists.view?.limit && !waits.flights && !airlineOut && snapshot.sessions?.vamsys !== 'checking'
    && (!snapshot.jumpseat || ['done', 'alreadyThere'].includes(snapshot.jumpseat.at)) && !lost && !busy;
  // Those of a flight the pilot chose were there, and went with the list they were read from: once for each newer list.
  const craftOf = useRef<Key | null>(null);
  if (row && (fleet?.at === 'ready' || fleet?.at === 'reading')) craftOf.current = row;
  const renew = !!given.airline.row && still.at === 'listed' && sameRow(craftOf.current, row) && (!fleet || fleet.at === 'none');
  const due = row && free && !openBooking && !asking && (renew || (match?.row && !fleet)) ? JSON.stringify([row.to, row.callsign, row.departs, renew && lists.view?.readAt]) : null, came = useRef(new Set<string>());
  useEffect(() => {
    if (!due) return;
    const read = () => {
      if (came.current.has(due) || !inFront()) return;
      came.current.add(due);
      lists.aircraft(row!, true);
    };
    read();
    window.addEventListener('focus', read);
    return () => window.removeEventListener('focus', read);
  }, [due, lists.view?.version]);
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
  return {
    go, lost, setup, accounts: accountsOf(setup), offer, scenario, kind, airline, online, planned, netOf, lacks, identity, lists, listFrom, openBooking, leaves, at, off: at === 'notInUse' ? lists.view?.off ?? null : null, airlineOut,
    silent, waiting, row, gone, offList, rowFrom, fleet, fleetReads, fleetRefused, fleetEntry, lastFlown, madePlan, plan, otherFlight: otherFlight ? { before: planFor ?? null } : null, airframe, typed, fields, typedType, byPlan, profiles, profileId, profileName, pickProfile, callsignOf, otherAirline,
    from, to, fromSays, toSays, offered, stands, same, simElsewhere, registration, type, callsign, departureAt, soon: airline && !time, departure, hhmm, chosen,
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
    setAirline, setPlanned, setTyped, typeFrom, typeTo, standsAgain, swap, usePlan, pickScenario, pickAirline, dropAirline, pickFlown, openAircraft, openCraft, hold, way, back,
    events, eventFilter, setEventFilter, eventAirport, setEventAirport, eventsOpen, setEventsOpen, allEvents, setAllEvents,
    eventsFailed: reading.failed, eventsRetrying: reading.retrying, eventsAgain: reading.again, eventsRefused: reading.refused, networkReading: reading.networkReading, readNetworkEvents: reading.readNetwork, openEvents, pressEvents, pickEventAirport, vamsysIn, reads, airlineSaved,
    eventsOn: onNow(events, served), flyToEvent, unread, served, badgesOf, chips, flights,
  };
}
export type Fly = ReturnType<typeof useFly>;
