// The form before a flight, with its presses. What is chosen, what is read when, and what Dispatch sends is useFly.ts, as on the page of
// today; the presses go out by wire/actions.ts. Here is only which choice of a box is which of its calls.
import { useContext, useEffect, useLayoutEffect, useMemo, useRef, useState, useSyncExternalStore } from 'react';
import { airportNames, distanceNm, lookUpAirport } from '../../airports.ts';
import type { EventFilter } from '../../events.ts';
import { FormFlowContext } from '../../flowView.ts';
import { PlacesContext } from '../../places.ts';
import { airlineTime, checks, cleaned, flightOf, flightsTo, formOf, presetTime, wayOff, type BoxId, type Form, type FormLink, type FormTold, type PlaceNames } from '../../stage/form.ts';
import { jumpseatRow, type JumpseatPick } from '../../stage/beforeCases.ts';
import { fromSetup } from '../../stage/formLine.ts';
import { recentOf } from '../../stage/recent.ts';
import { activities } from '../../wire/activities.ts';
import { BookContext } from '../../book.ts';
import { ASK, SITE } from '../../oldNames.ts';
import { neverByItself } from '../../startFields.ts';
import { answered, done, noStart, StartContext } from '../../startView.ts';
import type { FlightRow, SetupView } from '../../state.ts';
import { accountsOf, useFly } from '../../useFly.ts';
import { scenarioFor, type FlightKind } from '../../viewModel.ts';
import type { SelectOption } from '../../ui/form/SelectBox.tsx';
import { folded, placeLine, townOf } from '../../wire/placeName.ts';
import { useOutside } from '../outside.tsx';
import type { PageProps } from '../registry.ts';
import { useOneReport } from './oneReport.ts';

const NEED = '[data-need="true"]';
const boxAt = (press: string) => document.querySelector<HTMLElement>(`.wl-select-box[data-press="${press}"]`);

/** The letters in the field for where to, and what is known of them, for one way to fly. */
interface Typed { text: string; at: 'known' | NonNullable<FormTold['unknown']>['why']; kind: FlightKind | null }
const EMPTY: Typed = { text: '', at: 'short', kind: null }, SHUT: JumpseatPick = { opened: false, to: '' };

export function useBefore({ told, lost, place: here, actions }: Pick<PageProps, 'told' | 'lost' | 'place' | 'actions'>) {
  const { draft, change, reads, flownOn, events: between } = useContext(StartContext) ?? noStart, go = useContext(PlacesContext), book = useContext(BookContext), place = __TABLET__ ? 'device' : here, press = actions.press, outside = useOutside(actions);
  const calls = useRef(reads);
  calls.current = reads;
  const lists = useMemo(() => {
    const view = () => calls.current.view();
    return {
      view, profiles: reads.profiles && ((type: string, registration: string) => calls.current.profiles!(type, registration)),
      read: (again: boolean) => answered(press('fly.lists.read', { again }), view),
      aircraft: (to: string, callsign: string | null, departs: string | null, version: string) => answered(press('fly.lists.aircraft', { to, callsign, departs, version }), view),
      switchAirline: (id: string, name: string) => answered(press('fly.airline.switch', { id, name }), view),
      readProfiles: (type: string, registration: string) => answered(press('fly.profiles.read', { type, registration }), () => calls.current.profiles!(type, registration)),
      show: () => answered(press('fly.lists.show'), view), choose: () => answered(press('fly.airline.choose'), view), notices: () => answered(press('fly.notices'), view),
      jumpseat: (icao: string, notThrough: boolean) => answered(press('fly.jumpseat', { icao, notThrough }), view), open: () => answered(press('fly.airline.open'), async () => told as never),
      readEvents: (again: boolean) => answered<unknown>(press('fly.events.read.airline', { again }), async () => undefined), readNetworkEvents: () => answered<unknown>(press('fly.events.read.network'), async () => undefined),
    };
  }, [press]);
  // What a press still waits for is shown as it was asked, on every page: "Go on" starts that and nothing else.
  const waits = told.found?.scenario;
  const set = told.setup, has = accountsOf(set), fly = useFly({
    snapshot: told, lost, lists: { ...lists, events: reads.events }, draft: neverByItself(waits ? { ...draft, scenario: waits } : draft, set.featured, { airline: has.airline, planned: has.planner }), change,
    start: (typed) => done(press('fly.dispatch', typed)), signIn: (site) => done(press('fly.signIn', { site })), checkSessions: () => done(press('fly.sessions')), checkPlan: () => done(press('fly.checkPlan')),
  });

  // Before the page is painted: the line over the head changes with the choice.
  const tellFlow = useContext(FormFlowContext);
  useLayoutEffect(() => { tellFlow(fly.scenario); return () => tellFlow(null); }, [tellFlow, fly.scenario]);

  // The airport for a jumpseat that the pilot chooses. It shuts when the lists are read again or a jumpseat begins, so it never comes back with an old one.
  const [jumpseat, setJumpseat] = useState<JumpseatPick>(SHUT), { ready, leaves } = jumpseatRow(told, fly, false);
  useEffect(() => setJumpseat(SHUT), [ready, fly.at, leaves, fly.kind]);

  // The name for the greeting, and how many apps start: read once, as nothing of it changes on this page.
  const [setup, setSetup] = useState<SetupView | null>(null);
  useEffect(() => {
    let gone = false;
    void press('set.read', { turn: 0 }).then((out) => { if (!gone && out.end === 'done') setSetup(out.answer); });
    return () => { gone = true; };
  }, [press]);
  const { send } = fly, { name, apps } = fromSetup(setup, place);

  useSyncExternalStore(airportNames.subscribe, airportNames.snapshot, airportNames.snapshot);
  const names = (code: string): PlaceNames => { const a = airportNames.get(code); return { line: placeLine(a), town: townOf(a), find: a ? [a.name, a.city, a.country, a.iata, placeLine(a), folded(`${a.city ?? ''} ${a.name ?? ''}`)].filter(Boolean).join(' ') : '' }; };
  const far = (from: string, to: string) => distanceNm(airportNames.get(from), airportNames.get(to));
  // Where to as it is typed, with what became of it. What holds Dispatch back follows from it alone, and it goes with the field: once there is an airport, or another way to fly.
  const [kept, setKept] = useState<Typed>(EMPTY), typed = kept.text && !fly.to && kept.kind === fly.kind ? kept : EMPTY;
  if (typed !== kept) setKept(typed);
  const newest = useRef({ fly, typed });
  newest.current = { fly, typed };
  const asked = !typed.text ? fly.way?.to ?? null : typed.at === 'known' ? typed.text : null;
  // Only a free flight could start without an airport, so only there the first letters hold Dispatch back.
  const unknown: FormTold['unknown'] = !typed.text || typed.at === 'known' || (typed.at === 'short' && fly.kind !== 'free') ? null : { code: typed.text, why: typed.at };
  const looking = useSyncExternalStore(actions.subscribe, () => actions.running().some((r) => r.id === 'fly.sessions'));
  const form: Form = formOf({ s: told, fly, lost, name, asked, typed: typed.text || (fly.way?.to ?? ''), unknown, place: names, far, jumpseat, act: activities['act.jumpseat'] });

  // One press of the question at a time: a second beside it would be about what was found before.
  const its = form.case?.found, asking = useSyncExternalStore(actions.subscribe, () => actions.running().find((r) => r.id === 'fly.airline.open' || (r.id.startsWith('found.') && r.id !== 'found.back'))?.id ?? null);
  const opens = !lost && !!its && [form.case!.press, ...its.links].some((l) => l?.press === 'fly.airline.open');
  // The pilot comes back from the airline's site. The core looks once for each opening, and not where none was opened.
  // On the sim's tablet that look would ask "Open on the PC?" without a press: "Look again" is there.
  useEffect(() => {
    // Nor from a phone: the pages were opened on the PC, and there the pilot comes back.
    if (!opens || __TABLET__ || place !== 'pc') return undefined;
    const back = () => { if (document.visibilityState !== 'hidden') void press('found.back'); };
    window.addEventListener('focus', back);
    document.addEventListener('visibilitychange', back);
    return () => { window.removeEventListener('focus', back); document.removeEventListener('visibilitychange', back); };
  }, [opens, press, place]);
  /** Another way to fly, or the other network, was chosen: a Dispatch that waits for the look goes with it, so that it can't start beside. */
  const leave = () => { if (told.found?.places.length) fly.tell(done(press('found.leave'))); };

  useEffect(() => {
    if (!flownOn?.current) return;
    flownOn.current = false;
    document.querySelector<HTMLElement>('.wl-where-to__field')?.focus();
  });

  // "Flights to" an airport was pressed on the page of the events: the airline's flights with it, and their list opens once they are there; else it is where to.
  const [opensList, setOpensList] = useState(false);
  useEffect(() => {
    const code = between?.wanted.current;
    if (!code || !fly.pickEventAirport || fly.busy) return;
    between.wanted.current = null;
    fly.pickEventAirport(code);
    setKept(EMPTY);
    if (fly.airline) setOpensList(true);
  });
  useEffect(() => {
    if (!opensList || !fly.lists.view) return undefined;
    // After the page has given the focus to its heading.
    const timer = window.setTimeout(() => { setOpensList(false); if (fly.flights.length && !document.querySelector('.wl-select-box__panel')) boxAt('fly.lists.aircraft')?.click(); });
    return () => window.clearTimeout(timer);
  }, [opensList, !!fly.lists.view]);
  useEffect(() => () => { if (between) between.wanted.current = null; }, []);
  // The flight in the box is gone from a newer list: the list opens, once for each.
  const stood = useRef(false);
  useEffect(() => {
    if (fly.row) stood.current = true;
    else if (stood.current && !fly.busy) { stood.current = false; if (fly.gone) setOpensList(true); }
  }, [fly.row, fly.gone, fly.busy]);

  // After a choice the focus goes to the box that is missing now, else it stays at the one that was pressed.
  const next = useRef<{ press: string; opens?: true } | null>(null);
  useEffect(() => {
    const to = next.current;
    if (!to) return;
    next.current = null;
    const need = document.querySelector<HTMLElement>(NEED), at = need ?? boxAt(to.press);
    at?.focus();
    if (to.opens) need?.click();
  });

  const another = (registration: string) => {
    fly.setPlanned({ airframe: null, simType: null });
    fly.setTyped({ pick: null, another: true, registration, type: null, anotherType: false });
  };
  const craft = (id: string) => {
    if (fly.airline) return fly.setAirline({ fleet: id });
    const frame = id.startsWith('frame-') ? id.slice('frame-'.length) : null;
    fly.setPlanned({ airframe: frame, simType: null });
    fly.setTyped({ pick: frame ? null : fly.fields.entries.find((a) => a.registration === id) ?? null, another: false, registration: null, type: null, anotherType: false });
  };
  // The time that is preset stays the preset one and moves on with the clock.
  const time = (id: string) => (fly.airline ? fly.setAirline({ departure: airlineTime(fly.row, told.now, id) }) : fly.setTyped({ departure: id === presetTime(fly) ? null : id }));
  // The rows of the open list stay while another kept list comes under it, and each can still be chosen.
  const openRows = useRef<FlightRow[]>([]), idOf = (r: FlightRow) => JSON.stringify([r.to, r.callsign, r.departs]);
  const pickFlight = (id: string) => { const row = flightOf(fly, id) ?? openRows.current.find((r) => idOf(r) === id); if (row) fly.pickAirline(row); };
  const from = (code: string) => (code === fly.offered?.icao ? fly.standsAgain() : fly.typeFrom(code));
  const way = (id: string) => {
    setKept(EMPTY);
    const other = id.startsWith('airline-') ? fly.identity?.list?.find((a) => a.id === id.slice('airline-'.length)) : null;
    if (other || id !== fly.kind) leave();
    if (other) {
      if (!fly.airline) fly.pickScenario(scenarioFor('airline', fly.netOf('airline')));
      return fly.lists.switchAirline(other.id, other.name);
    }
    const kind = id === 'airline' || id === 'planned' ? id : 'free';
    fly.pickScenario(scenarioFor(kind, fly.netOf(kind)));
  };
  const picks: Record<BoxId, (id: string) => void> = {
    way, jump: (id) => setJumpseat({ opened: true, to: id }), flight: pickFlight, craft, from, to: fly.typeTo, dep: time, type: (id) => fly.setPlanned({ simType: id }), call: (id) => fly.setTyped({ callsign: id }), prof: fly.pickProfile,
  };
  const pick = (box: Form['boxes'][number], id: string) => { next.current = { press: box.press }; picks[box.id](id); };
  const take = (box: Form['boxes'][number], text: string) => {
    if (!box.free) return;
    const now = cleaned[box.free](text);
    next.current = { press: box.press };
    if (box.free === 'registration') another(now);
    else picks[box.id](now);
  };
  /** An airport that was typed or pressed for where to. A flight of the airline is only ever one of its list. */
  const where = (code: string, offered = false) => {
    const put = (at: Typed['at']): Typed => { const now: Typed = { text: code, at, kind: fly.kind }; fly.hold(); setKept(now); return now; };
    const rows = fly.airline ? flightsTo(fly, code) : [], flown = fly.airline ? null : fly.offer?.flown?.find((r) => r.from === fly.from && r.to === code);
    if (!rows.length && !offered) {
      // Only an airport the directory holds.
      // The page may be drawn anew before the answer, and the letters may be others by then.
      const mine = put('looking'), answer = (at: 'known' | 'none' | 'noAnswer') => {
        const now = newest.current;
        if (now.typed !== mine) return;
        if (at !== 'known' || now.fly.airline) return void put(at);
        next.current = { press: 'fly.pick.to' };
        now.fly.typeTo(code);
      };
      return void lookUpAirport(code).then((found) => answer(found ? 'known' : 'none'), () => answer('noAnswer'));
    }
    if (!fly.airline) { next.current = { press: 'fly.pick.to' }; return flown ? fly.pickFlown(code) : fly.typeTo(code); }
    put('known');
    // A flight from another airport than that of From is the pilot's to choose, by its row.
    if (rows.length === 1 && (!fly.from || (rows[0].from ?? fly.leaves) === fly.from)) { next.current = { press: 'fly.lists.aircraft' }; pickFlight(idOf(rows[0])); }
    else if (rows.length) next.current = { press: 'fly.lists.aircraft', opens: true };
  };
  const airports = async (typed: string): Promise<SelectOption[]> => {
    const out = await press('fly.airports.find', { typed });
    if (out.end !== 'done') throw new Error(out.end);
    return out.answer.map((a) => { airportNames.put(a); return { id: a.icao, text: a.icao, second: placeLine(a) ?? undefined }; });
  };
  const again = (box: Form['boxes'][number]) => {
    if (box.id === 'prof') fly.profiles.again?.();
    else if (box.id === 'craft' && !fly.offList) { if (fly.row) fly.lists.aircraft(fly.row); }
    else if (box.failed?.leaves) setOpensList(true);
    else fly.lists.again();
  };
  const mayAnswer = useOneReport();
  const answer = (id: 'fly.reportSent' | 'fly.withoutReport', flight?: string) => {
    if (flight && mayAnswer(flight)) fly.tell(done(press(id, { flight })));
  };
  const presses: Record<string, (args: NonNullable<FormLink['args']>) => void> = {
    'fly.signIn': ({ airline }) => fly.sign(airline ? SITE.airline : fly.signedOut ?? SITE.airline), 'fly.lists.show': fly.lists.show, 'fly.lists.read': fly.lists.again, 'fly.airline.choose': fly.lists.choose, 'fly.notices': fly.lists.notices,
    'fly.checkPlan': fly.checkPlan, 'fly.plan.use': ({ use }) => fly.usePlan(!!use), 'fly.swap': fly.swap,
    'plg.toPlugins': ({ plugin }) => go('settings', { plugin, ...(form.case?.id !== 'account' && { switched: true }) }),
    'fly.airline.open': fly.openAirline, 'found.answer': () => go(null), 'dis.skip': ({ flight }) => { if (flight) fly.tell(done(press('dis.skip', { flight, ask: ASK.complete }))); },
    'found.fly': ({ from, to, plan }) => { if (from && to) fly.tell(done(press('found.fly', { scenario: fly.airline ? fly.scenario : scenarioFor('airline', fly.netOf('airline')), from, to, plan }))); }, 'found.notItsPlan': ({ plan }) => { if (plan) fly.tell(done(press('found.notItsPlan', { plan }))); },
    'found.other': () => { fly.hold(); fly.tell(done(press('found.other'))); }, 'found.look': () => fly.tell(done(press('found.look'))), 'found.goOn': () => fly.tell(done(press('found.goOn'))), 'found.signIn': () => fly.tell(done(press('found.signIn'))),
    'found.leave': () => { leave(); const kind = fly.accounts.planner && !wayOff(told, 'planned') ? 'planned' : 'free'; fly.pickScenario(scenarioFor(kind, fly.netOf(kind))); },
    'fly.recent.all': () => go('logbook'),
    'fly.jumpseat': ({ icao, notThrough }) => { if (icao) fly.lists.jumpseat(icao, !!notThrough); }, 'fly.jumpseat.other': ({ icao }) => setJumpseat(jumpseat.opened ? SHUT : { opened: true, to: icao ?? '' }),
    'fly.openTracker': ({ flight }) => { if (flight) fly.tell(done(press('fly.openTracker', { flight }))); },
    'end.stay': ({ flight }) => { if (flight) fly.tell(done(press('end.stay', { flight }))); }, 'end.disconnect': ({ flight }) => { if (flight) fly.tell(done(press('end.disconnect', { flight }))); },
    'fly.reportSent': ({ flight }) => answer('fly.reportSent', flight), 'fly.withoutReport': ({ flight }) => answer('fly.withoutReport', flight),
    'fly.lists.all': () => fly.setEventAirport(null), 'evt.site': ({ page }) => { if (page) void outside('evt.site', { page }); },
    // An own route begins where the aircraft stands, unless the airport was typed for the airline's own.
    'fly.ownRoute': ({ icao }) => { const leaves = fly.from || fly.leaves; fly.pickScenario(scenarioFor('planned', fly.netOf('planned'))); if (icao) { fly.setEventAirport(null); return fly.flyToEvent(icao, leaves); } fly.setPlanned({ ...(asked && { to: asked, toBy: typed.text ? 'typed' as const : 'suggested' as const }), planId: null, ...(leaves && { from: leaves === fly.offered?.icao || (!asked && fly.simElsewhere(leaves)) ? null : leaves, fromBy: 'typed' as const }) }); },
  };
  return {
    /** Over the flights: pressed again it is off. */
    first: (id: string) => (id === 'airport' ? fly.setEventAirport(null) : fly.setEventFilter(fly.eventFilter === id ? null : id as EventFilter)),
    form, fly, checks, apps, looking, names, asking, recent: recentOf(told, (code) => names(code).town), open: (id: string) => book?.open(id), pick, take, where, airports, again,
    typed: (text: string) => { fly.hold(); setKept({ text, at: 'short', kind: fly.kind }); }, opened: (box: Form['boxes'][number]) => { if (box.id === 'craft') fly.openCraft(); else if (box.id === 'flight') openRows.current = (fly.lists.view?.flights ?? []).map((r) => ({ ...r, from: r.from ?? fly.leaves })); }, network: (id: string) => { if ((id === 'online') !== fly.online) leave(); fly.pickScenario(scenarioFor(fly.kind, id === 'online')); }, // While a Dispatch runs nothing else of this page is sent. The Logbook only opens.
    press: ({ press: id, args = {} }: FormLink) => { if ((!fly.busy && !(its && (lost || asking))) || id === 'fly.recent.all') presses[id]?.(args); },
    /** Quiet, it opens the box that is missing. Else it sends the form as it is shown, once. */
    dispatch: () => { if (form.dispatch?.opens) document.querySelector<HTMLElement>(NEED)?.click(); else if (form.dispatch && !form.dispatch.disabled) void send(); },
  };
}
