// The form before a flight, with its presses. What is chosen, what is read when, and what Dispatch sends is useFly.ts, as on the page of
// today; the presses go out by wire/actions.ts. Here is only which choice of a box is which of its calls.
import { useContext, useEffect, useMemo, useRef, useState, useSyncExternalStore } from 'react';
import { airportNames, distanceNm } from '../../airports.ts';
import { PlacesContext } from '../../components/NavRail.tsx';
import { checks, cleaned, flightOf, flightsTo, formOf, neverByItself, ofToday, presetTime, routeIn, type BoxId, type Form, type PlaceNames } from '../../stage/form.ts';
import { fromSetup } from '../../stage/formLine.ts';
import { answered, done, noStart, StartContext } from '../../startView.ts';
import type { SetupView } from '../../state.ts';
import { accountsOf, useFly } from '../../useFly.ts';
import { scenarioFor } from '../../viewModel.ts';
import type { SelectOption } from '../../ui/form/SelectBox.tsx';
import { folded, placeLine, townOf } from '../../wire/placeName.ts';
import type { PageProps } from '../registry.ts';

const NEED = '[data-need="true"]';
const boxAt = (press: string) => document.querySelector<HTMLElement>(`.wl-select-box[data-press="${press}"]`);

export function useBefore({ told, lost, place: here, actions }: Pick<PageProps, 'told' | 'lost' | 'place' | 'actions'>) {
  const { draft, change, reads, flownOn } = useContext(StartContext) ?? noStart, go = useContext(PlacesContext), place = __TABLET__ ? 'device' : here, press = actions.press;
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
      // The page of today has these until their cases are built here.
      show: view, choose: view, jumpseat: view,
    };
  }, [press]);
  const set = told.setup, has = accountsOf(set), fly = useFly({
    snapshot: told, lost, lists, draft: neverByItself(draft, set.featured, { airline: has.airline, planned: has.planner }), change,
    start: (typed) => done(press('fly.dispatch', typed)), signIn: async () => {}, checkSessions: () => done(press('fly.sessions')), checkPlan: () => done(press('fly.checkPlan')),
  });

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
  const [asked, setAsked] = useState<string | null>(null);
  const looking = useSyncExternalStore(actions.subscribe, () => actions.running().some((r) => r.id === 'fly.sessions'));
  const form: Form = formOf({ s: told, fly, lost, name, asked, place: names, far });

  useEffect(() => {
    if (!flownOn?.current) return;
    flownOn.current = false;
    document.querySelector<HTMLElement>('.wl-where-to__field, #fly-to')?.focus();
  }, [flownOn]);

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
  // The time that is preset stays the preset one, so it is sent as it is and moves on with the clock.
  const time = (hhmm: string) => { const own = hhmm === presetTime(fly) ? null : hhmm; if (fly.airline) fly.setAirline({ departure: own }); else fly.setTyped({ departure: own }); };
  const pickFlight = (id: string) => { const row = flightOf(fly, id); if (row) { setAsked(null); fly.pickAirline(row); } };
  const from = (code: string) => (code === fly.offered?.icao ? fly.standsAgain() : fly.typeFrom(code));
  const to = (id: string) => {
    const route = routeIn(id), row = route && fly.offer?.flown?.find((r) => r.from === route.from && r.to === route.to);
    if (row) fly.pickFlown(row);
    else fly.typeTo(id);
  };
  const way = (id: string) => {
    setAsked(null);
    const other = id.startsWith('airline-') ? fly.identity?.list?.find((a) => a.id === id.slice('airline-'.length)) : null;
    if (other) {
      if (!fly.airline) fly.pickScenario(scenarioFor('airline', fly.netOf('airline')));
      return fly.lists.switchAirline(other.id, other.name);
    }
    const kind = id === 'airline' || id === 'planned' ? id : 'free';
    fly.pickScenario(scenarioFor(kind, fly.netOf(kind)));
  };
  const picks: Record<BoxId, (id: string) => void> = {
    way, flight: pickFlight, craft, from, to, dep: time, type: (id) => fly.setPlanned({ simType: id }), call: (id) => fly.setTyped({ callsign: id }), prof: fly.pickProfile,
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
  const where = (code: string) => {
    if (!fly.airline) { next.current = { press: 'fly.pick.to' }; return fly.typeTo(code); }
    const rows = flightsTo(fly, code);
    setAsked(code);
    if (rows.length === 1) { next.current = { press: 'fly.lists.aircraft' }; pickFlight(JSON.stringify([rows[0].to, rows[0].callsign, rows[0].departs])); }
    else if (rows.length > 1) next.current = { press: 'fly.lists.aircraft', opens: true };
  };
  const airports = async (typed: string): Promise<SelectOption[]> => {
    const out = await press('fly.airports.find', { typed });
    if (out.end !== 'done') throw new Error(out.end);
    return out.answer.map((a) => { airportNames.put(a); return { id: a.icao, text: a.icao, second: placeLine(a) ?? undefined }; });
  };
  const again = (box: Form['boxes'][number]) => {
    if (box.id === 'prof') fly.profiles.again?.();
    else if (box.id === 'craft') { if (fly.row) fly.lists.aircraft(fly.row); }
    else fly.lists.again();
  };
  const presses: Record<string, () => void> = {
    'fly.checkPlan': fly.checkPlan, 'fly.plan.use': () => fly.usePlan(!fly.plan), 'fly.swap': fly.swap,
    'plg.toPlugins': () => go('settings', { plugin: form.way?.plugin, switched: true }),
    'fly.ownRoute': () => { fly.pickScenario(scenarioFor('planned', fly.netOf('planned'))); fly.setPlanned({ to: asked!, toBy: 'typed', planId: null, ...(fly.leaves && { from: fly.leaves === fly.offered?.icao ? null : fly.leaves, fromBy: 'typed' as const }) }); setAsked(null); },
  };
  return {
    form, fly, checks, apps, looking, names, today: ofToday(told, fly), pick, take, where, airports, again,
    unasked: () => setAsked(null), network: (id: string) => fly.pickScenario(scenarioFor(fly.kind, id === 'online')), press: (id: string) => presses[id]?.(),
    /** Quiet, it opens the box that is missing. Else it sends the form as it is shown, once. */
    dispatch: () => { if (form.dispatch?.opens) document.querySelector<HTMLElement>(NEED)?.click(); else if (form.dispatch && !form.dispatch.disabled) void send(); },
  };
}
