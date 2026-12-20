// What a flight with a plan adds to the flight screen: the plan's figures beside the recorded ones, each tagged, and
// the sections of Prepare. It starts from the screen without a plan and changes what the plan changes.
import { askQueue, dueAsk, isStartAsk, toolOfAsk } from './asks.ts';
import { atcMeasure, atcRows } from './atcAhead.ts';
import type { AheadItem, AlsoRow, Screen, Section, Text, Vital } from './flightScreen.ts';
import { airportCard, briefing, controllerRows, filingDiffer, onlineRow, runwayVital, why } from './network.ts';
import { against, beside, countdown, planLine, ticking } from './plan.ts';
import type { PlanAsk, Check, Loading, Network, Plan, PlanRead, RoutePlace, Snapshot } from './state.ts';
import { toolOf } from './tools.ts';
import { altitudeText, durationParts, durationText, formatAge, formatNumber, formatTime, isAirline, scenarioName, shortDate } from './viewModel.ts';

const METHOD_ROUTE = 'Computed by wayPoint on the plan route: the distance between the plan\'s fixes from where you are.';

const planMeasure = (plan: Plan, method: string) => ({
  source: 'SimBrief plan', age: `Plan read ${formatTime(plan.pickedAt)}`, stale: false,
  method: plan.converted ? `${method} Weights converted from pounds.` : method,
});

function planned(key: string, label: string, icon: string, value: Text[] | null, plan: Plan, method: string, more: Partial<Vital> = {}): Vital {
  return { key, label, icon, value, state: value ? 'ok' : 'unknown', flag: value ? undefined : 'Not on the plan', measure: planMeasure(plan, method), ...more };
}

/** How much the sim's last reading still says: the same rules as a live value without a plan. */
export interface Freshness { lost: boolean; silent: boolean; stale: boolean; flag: string }

/** A figure worked out from the last reading is as old as that reading. */
const aged = (v: Vital, stale: boolean, flag: string): Vital => (stale && v.value && v.state !== 'plan'
  ? { ...v, state: 'stale', flag, measure: { ...v.measure, stale: true } } : v);

const checkStates: Record<Check['state'], { status: AlsoRow['status']; word: string }> = {
  matches: { status: 'ok', word: 'Matches' }, waiting: { status: 'waiting', word: 'Waiting' },
  differs: { status: 'needs-you', word: 'Differs' }, cantTell: { status: 'waiting', word: 'Not compared' },
};

function checkRows(s: Snapshot): AlsoRow[] {
  const origin = s.flight?.plan?.from ?? s.flight?.start?.from;
  const names: Record<Check['id'], { label: string; icon: string }> = {
    tonights: { label: "Plan is tonight's", icon: 'route' },
    filing: { label: 'Filed plan', icon: 'radio-tower' },
    atOrigin: { label: `Aircraft at ${origin}`, icon: 'plane' },
    aircraft: { label: 'Aircraft as picked', icon: 'plane' },
    callsign: { label: 'Callsign on VATSIM', icon: 'id-card' },
  };
  return (s.flight?.checks ?? []).map((c) => ({
    key: c.id, ...names[c.id],
    status: checkStates[c.state].status,
    // Something filed or flown under other words doesn't match; a plan or a place differs.
    value: c.state === 'differs' && (c.id === 'filing' || c.id === 'callsign') ? "Doesn't match" : checkStates[c.state].word,
    note: c.note,
  }));
}

/** The loading phase as one word. */
function loadingWord(loading: Loading | null | undefined): string {
  if (!loading) return 'Not followed';
  const items = [loading.boarding, loading.refuel].filter((i) => i.state !== 'absent');
  if (items.length === 0 || items.some((i) => i.state === 'cantTell')) return 'Not known';
  if (items.every((i) => i.state === 'done')) return 'Done';
  if (loading.boarding.state === 'running') return 'Boarding';
  if (loading.refuel.state === 'running') return 'Refuelling';
  if (items.some((i) => i.state === 'unavailable')) return 'Not available';
  return 'Not yet';
}

const loadItems = (loading: Loading | null | undefined) => (loading ? [loading.boarding, loading.refuel] : []);

/**
 * Nothing speaks against pushing back: the sim is on, no check differs or waits, and each followed loading item is
 * done or can't be followed.
 */
function ready(s: Snapshot): boolean {
  const { plan, checks = [], loading } = s.flight!;
  return !!plan && (s.sim.state === 'running' || s.sim.state === 'paused')
    // The aircraft check is a warning: the pilot may fly the airline's choice.
    && checks.filter((c) => c.id !== 'aircraft').every((c) => c.state === 'matches' || c.state === 'cantTell')
    && loadItems(loading).every((i) => i.state !== 'notYet' && i.state !== 'called' && i.state !== 'running');
}

/** The loading vital's source: GSX, and the phase Any2GSX says where it is in the flow. */
function loadingMeasure(loading: Loading | null | undefined) {
  const any2 = loading?.any2Gsx;
  return {
    source: any2 ? 'GSX: boarding count and states; Any2GSX: phase' : 'GSX', stale: false,
    method: [
      'As GSX reports it. wayPoint sends nothing.',
      any2 ? (any2.answering && any2.phase ? `Any2GSX phase: ${any2.phase}.` : "Any2GSX isn't answering, so its phase is not known.") : '',
    ].filter(Boolean).join(' '),
  };
}

/** A read under way is shown whether or not a plan is picked. */
const planReading = (s: Snapshot) => (s.flight!.planRead?.state === 'checking' ? 'plan' as const : undefined);

/** And so is one that got nothing. */
function readLine(s: Snapshot): string | undefined {
  const read = s.flight!.planRead;
  return read?.state === 'failed' ? `${read.message ?? "SimBrief can't be read"}.` : undefined;
}

function prepareVitals(base: Screen, s: Snapshot, fresh: Freshness): Vital[] {
  const flight = s.flight!;
  const { plan, planRead, start, checks = [] } = flight;
  const network = flight.network;
  // Before the booking's plan is read no airport is known, so no runway either.
  const keep = network?.departure.icao
    ? [runwayVital(network, network.departure, true, 'Runway in use', 'prepare', s.now), ...base.vitals.filter((v) => v.key === 'wind')]
    : base.vitals.filter((v) => v.key === 'wind' || v.key === 'qnh');
  const passed = checks.filter((c) => c.state === 'matches').length;
  if (!plan) {
    const latest = planRead?.latest;
    const value = planRead?.state === 'failed' ? 'SimBrief not read'
      : latest?.verdict === 'notTonights' || latest?.verdict === 'cancelled' ? "Not tonight's" : 'None yet';
    const note = planReading(s) ? undefined : planRead?.state === 'failed' ? readLine(s)
      : latest?.verdict === 'notAirline' ? 'No airline plan in SimBrief yet.'
      : latest?.verdict === 'cancelled' ? `That plan belongs to a flight you cancelled, or is older than the cancel. ${
        isAirline(start?.scenario) ? 'Make a new plan for your booking, or book again.' : 'Make a new one.'}`
      : latest?.verdict === 'notTonights' ? `SimBrief's latest was made ${shortDate(latest.madeAt)} ${formatTime(latest.madeAt)}.` : undefined;
    const measure = {
      source: 'SimBrief', age: planRead?.at ? `Read ${formatTime(planRead.at)}` : 'not read yet', stale: false,
      method: isAirline(start?.scenario)
        ? 'Your latest plan there, read once when you press I\'ve booked it, never by itself.'
        : "The plan made with wayPoint's own plan id, or your latest plan there if there is none. Read once when you press I've generated it, never by itself.",
    };
    const word = (key: string, label: string, icon: string, text: string, more: Partial<Vital>): Vital =>
      ({ key, label, icon, value: [{ text }], words: true, state: 'ok', measure, ...more });
    // Loading is still to come only while the pilot makes the plan and GSX hasn't begun.
    const expected = !flight.asks?.some((a) => a.id === 'makePlan' && a.state === 'skipped')
      && !loadItems(flight.loading).some((i) => i.state === 'called' || i.state === 'running' || i.state === 'done');
    return [
      word('plan', 'Plan', 'route', value, { also: note, reading: planReading(s), plan: start ? (start.from ? `It must go ${start.from} to ${start.to}.` : 'It brings the airports.') : undefined }),
      word('checks', 'Checks', 'clipboard', 'None yet', { plan: 'They start with the plan.' }),
      aged(word('loading', 'Loading', 'fuel', loadingWord(flight.loading), {
        plan: flight.loading && expected ? 'In GSX.' : undefined,
        ...(flight.loading ? { measure: loadingMeasure(flight.loading) } : {}),
      }), fresh.stale, fresh.flag),
      ...keep,
    ];
  }
  const off = plan.times.offBlocks;
  const left = off ? ticking(off, s.now) : null;
  return [
    aged(planned('offBlocks', left?.late ? 'Off blocks' : 'Off blocks in', 'off-blocks',
      left ? [{ text: left.text, unit: left.unit }] : null, plan, "The plan's off blocks time minus the time now.",
      { also: planLine('Plan', off), tone: left?.late ? 'warning' : undefined,
        plan: left ? (plan.times.takeOff ? `Take-off planned ${formatTime(plan.times.takeOff)}.` : undefined) : 'The plan has no off blocks time.' }),
    // The countdown runs on the core's clock: only a lost connection stops it.
    fresh.lost, fresh.flag),
    aged(planned('checks', 'Checks', 'clipboard', [{ text: String(passed), unit: `of ${checks.length}` }], plan,
      'A check compares two values that each have a source.', { also: passed === 1 ? 'matches' : 'match', reading: planReading(s), plan: readLine(s) }),
    fresh.stale, fresh.flag),
    aged(planned('loading', 'Loading', 'fuel', [{ text: loadingWord(flight.loading) }], plan, 'As GSX reports it. wayPoint sends nothing.',
      { words: true, measure: loadingMeasure(flight.loading) }), fresh.stale, fresh.flag),
    ...keep,
  ];
}

const side = (label: string, icon: string, code: string) => ({ label, icon, code });

function differ(s: Snapshot): Section | null {
  const flight = s.flight!;
  const { plan, start, checks = [] } = flight;
  if (!start || !plan) return null;
  const open = { what: 'open', words: isAirline(start.scenario) ? 'Open vAMSYS' : 'Open SimBrief' } as const;
  const again = { what: 'read', words: 'Read the plan again' } as const;
  const tonights = checks.find((c) => c.id === 'tonights');
  if (tonights?.state === 'differs') {
    const fromDiffers = plan.from !== start.from;
    const [theirs, mine] = fromDiffers ? [plan.from, start.from] : [plan.to, start.to ?? ''];
    return {
      kind: 'differ', title: `Plan goes ${fromDiffers ? 'from' : 'to'} ${theirs}. You typed ${mine}.`,
      sides: [
        side(`The plan in SimBrief, made ${formatTime(plan.madeAt)}`, 'route', theirs),
        side(`You typed at Start, ${formatTime(start.at)}`, 'pencil', mine),
      ],
      line: `Use the plan's airport makes this flight ${plan.from} to ${plan.to}. ${isAirline(start.scenario) ? "Open vAMSYS takes you back to your airline's site" : `Open SimBrief takes you back to plan ${start.from} to ${start.to}`}.`,
      actions: [{ what: 'useAirports', words: "Use the plan's airport" }, open, again],
    };
  }
  const at = checks.find((c) => c.id === 'atOrigin');
  if (at?.state === 'differs' && at.distanceNm !== null) {
    const away = `${formatNumber(at.distanceNm)} nm from ${plan.from}`;
    return {
      kind: 'differ', title: `Your aircraft is ${away}. The plan starts there.`,
      sides: [side('Your aircraft, in the sim', 'sim', away), side('The plan in SimBrief', 'route', plan.from)],
      line: `Load the ${plan.aircraftIcao ?? 'aircraft'} at ${plan.from} in the World Map. wayPoint sees it as soon as the flight loads.`,
      actions: [],
    };
  }
  return null;
}

/** The load ask is the one to show: current, or waiting behind "Refresh Pegasus", which asks for nothing on this screen. */
function loadDue(asks: PlanAsk[]): boolean {
  const due = dueAsk(asks);
  return due === 'loadAtOrigin'
    || (due === 'refreshPegasus' && asks.some((a) => a.id === 'loadAtOrigin' && a.state === 'waiting'));
}

function loadingSection(s: Snapshot): Section | null {
  const flight = s.flight!;
  const { loading, plan, asks = [] } = flight;
  if (!plan) return null;
  if (loadDue(asks) && s.sim.state !== 'off') {
    const check = flight.checks?.find((c) => c.id === 'atOrigin');
    return {
      kind: 'loading', title: 'This one is yours: wayPoint loads nothing into the sim.',
      items: [{
        name: `Check: aircraft at ${plan.from}`, tint: 'azure', icon: 'plane',
        figure: check?.state === 'cantTell' ? 'Not compared' : 'Waiting', small: check?.state === 'cantTell' ? undefined : 'for the flight to load',
        note: check?.state === 'cantTell' ? check.note : 'Load it in the World Map. wayPoint sees it as soon as the flight loads.',
      }],
    };
  }
  if (!loading || (loading.boarding.state !== 'running' && loading.refuel.state !== 'running')) return null;
  const items: Extract<Section, { kind: 'loading' }>['items'] = [];
  const { boarding, refuel, boarded, paxPlanned, fuelPlanKg } = loading;
  if (boarding.state !== 'absent') {
    const of = boarded !== null && paxPlanned ? { done: Math.min(100, Math.round((boarded / paxPlanned) * 100)), label: `${boarded} of ${paxPlanned}` } : null;
    items.push({
      name: 'Boarding', tint: 'sand', icon: 'passengers', figure: of?.label ?? boarding.words, small: of ? "GSX's own count" : undefined,
      progress: of ? { percent: of.done, label: `Boarding, ${of.label}` } : undefined,
      note: of ? `${paxPlanned} is the plan's passenger figure.` : undefined,
    });
  }
  if (refuel.state !== 'absent') {
    items.push({
      name: 'Fuel', tint: 'copper', icon: 'fuel', figure: refuel.words, small: 'no figure',
      note: fuelPlanKg === null ? undefined : `Block fuel ${formatNumber(fuelPlanKg)} kg`, plan: fuelPlanKg !== null,
    });
  }
  return { kind: 'loading', title: `Loading, in GSX${loading.any2Gsx ? ' and Any2GSX' : ''}. wayPoint watches and sends nothing.`, items };
}

/** The plan, while the filing is asked for: then whether or not the sim is closed. Else while it is to be opened. */
function planSection(s: Snapshot): Section | null {
  const { plan, checks = [], start, asks = [], planRead } = s.flight!;
  if (!plan || !start || !(dueAsk(asks) === 'submitFiling' || (s.sim.state === 'off' && loadDue(asks)))) return null;
  const matches = checks.some((c) => c.id === 'tonights' && c.state === 'matches');
  const fact = (name: string, icon: string, value: string | null, small?: string | null) => ({ name, icon, value: value ?? 'Not on the plan', small: small ?? undefined });
  return {
    kind: 'plan', title: `Tonight's plan, picked up ${formatTime(plan.pickedAt)}`,
    check: matches ? `Matches what you typed: ${start.from} to ${start.to}` : null,
    warn: checks.find((c) => c.id === 'aircraft' && c.state === 'differs')?.note ?? undefined,
    facts: [
      fact('Callsign', 'id-card', plan.callsign), fact('Aircraft', 'plane', plan.aircraftIcao, plan.registration),
      fact('Block fuel', 'fuel', plan.blockFuelKg === null ? null : `${formatNumber(plan.blockFuelKg)} kg`),
      fact('Alternate', 'alternate', plan.alternate),
      ...(planRead?.status ? [fact('Status', 'plane', planRead.status.line)] : []),
    ],
  };
}

function filingSection(s: Snapshot): Section | null {
  const { plan, checks = [], network, active } = s.flight!;
  // Once the flight has moved the checks are the frozen ones: the filing may have been corrected since, and the
  // read is no longer made.
  if (active || !plan || !network?.filing.differences.length || !checks.some((c) => c.id === 'filing' && c.state === 'differs')) return null;
  return {
    kind: 'differ', ...filingDiffer(network, plan.madeAt),
    actions: [{ what: 'filingRead', words: 'Check again', disabled: network.filing.reading }],
  };
}

/** One section at a time: the first that applies. */
function prepareSection(s: Snapshot): Section | null {
  const network = s.flight!.network;
  if (!network) return differ(s) ?? planSection(s) ?? loadingSection(s);
  return differ(s) ?? filingSection(s) ?? planSection(s) ?? loadingSection(s)
    ?? (network.briefing ? { kind: 'briefing', ...briefing(network) } : null);
}

/** A fuel figure from the plan, tagged; `none` says why there is none. Never the sim's. */
const fuelRow = (key: string, label: string, kg: number | null, note?: string, none = 'Not on the plan'): AlsoRow => (kg === null
  ? { key, icon: 'fuel', label, value: none }
  : { key, icon: 'fuel', label, value: `${formatNumber(kg)} kg`, state: 'plan', note });

function planRows(plan: Plan): AlsoRow[] {
  const rows: AlsoRow[] = [];
  const row = (key: string, icon: string, label: string, value: string | null, note?: string) => {
    if (value !== null) rows.push({ key, icon, label, value, note });
  };
  const first = plan.fixes.find((f) => f.ident !== 'TOC' && f.ident !== 'TOD' && (f.minutesFromTakeOff ?? 0) > 0);
  row('first', 'waypoint', 'First waypoint', first?.ident ?? null, 'plan');
  const level = plan.initialAltitudeFt === null ? null : altitudeText(plan.initialAltitudeFt, plan.initialAltitudeFt);
  row('level', 'altitude', 'Cruise level', level && [level.text, level.unit].filter(Boolean).join(' '), 'plan');
  const { takeOff, landing } = plan.times;
  row('trip', 'timer', 'Trip time', takeOff && landing
    ? durationParts(Date.parse(landing) - Date.parse(takeOff)).map((p) => `${p.text} ${p.unit}`).join(' ') : null, 'in the air, plan');
  if (plan.takeoffFuelKg !== null) rows.push({ ...fuelRow('tow', 'Take-off fuel', plan.takeoffFuelKg) });
  return rows;
}

/** What is known about the plan the aircraft gets: said quietly, with nothing to press. */
const statusRows = (status: PlanRead['status']): AlsoRow[] => (status ? [{ key: 'status', icon: 'plane', label: 'Status', value: status.line }] : []);

const offBlocksItem = (plan: Plan, now: string): AheadItem[] => (plan.times.offBlocks
  ? [{ icon: 'off-blocks', name: 'Off blocks', note: "The plan's time", when: formatTime(plan.times.offBlocks), min: countdown(plan.times.offBlocks, now).text }]
  : []);

/** What GSX is doing now, in words, or null. */
function loadingNow(loading: Loading | null | undefined): string | null {
  const [boarding, refuel] = [loading?.boarding.state === 'running', loading?.refuel.state === 'running'];
  return boarding && refuel ? 'Refuelling and boarding' : boarding ? 'Boarding' : refuel ? 'Refuelling' : null;
}

function prepareAhead(s: Snapshot, fresh: Freshness): AheadItem[] {
  const { plan, start, asks = [], place, loading } = s.flight!;
  const open = (id: string) => asks.find((a) => a.id === id && (a.state === 'current' || a.state === 'waiting'));
  const items: AheadItem[] = [];
  const origin = plan?.from ?? start?.from;
  const now = loadingNow(loading);
  if (now) items.push({ icon: 'passengers', name: 'Loading', note: 'In GSX: answer its prompts in the sim' });
  const airline = isAirline(start?.scenario);
  // The programs still to be started by hand are the bar's: what stands behind them is only later.
  const starts = asks.filter((a) => isStartAsk(a.id) && !a.inRest && (a.state === 'current' || a.state === 'waiting'));
  const inBar = starts.length ? 'Later in Prepare' : 'The ask in the bar';
  // The jumpseat and Pegasus rows never hold "Push back" up: the pilot may start Pegasus late, or skip the jumpseat.
  const aside: AheadItem[] = [];
  const side = (id: string, tool: string, name: string) => {
    if (!open(id)) return;
    const item = { icon: toolOf(tool).icon, name, note: inBar };
    items.push(item);
    aside.push(item);
  };
  // None of them holds "Push back" up.
  for (const a of starts) {
    const item = { icon: toolOf(toolOfAsk(a.id, start?.scenario)).icon, name: a.title, note: 'The ask in the bar' };
    items.push(item);
    aside.push(item);
  }
  // The order of the core's asks (AskId): the first row is drawn as the next one.
  const make = open('makePlan');
  // While wayPoint books, or after it, the booking comes first: a jumpseat no longer precedes it.
  const booking = !!make?.window;
  if (!booking) side('jumpseat', 'vamsys', 'Jumpseat');
  if (make) {
    const note = make.window === 'working' ? 'wayPoint is booking' : make.window === 'booked' ? 'Booked' : inBar;
    items.push(airline ? { icon: toolOf('vamsys').icon, name: make.window === 'working' ? 'Booking your flight' : 'Book the flight', note }
      : { icon: toolOf('simbrief').icon, name: make.title, note: inBar });
  }
  if (booking) side('jumpseat', 'vamsys', 'Jumpseat');
  if (open('submitFiling')) {
    items.push({
      icon: toolOf(airline ? 'vamsys' : 'myVatsim').icon, name: 'Submit the filing',
      note: s.flight!.network?.filing.canOpen && !airline ? (starts.length ? inBar : 'One press: the ask in the bar') : inBar,
    });
  }
  side('refreshPegasus', 'pegasus', 'Refresh Pegasus');
  if (open('loadAtOrigin')) items.push({ icon: 'sim', name: `Aircraft at ${origin}`, note: 'Load it in the World Map' });
  side('startPegasus', 'pegasus', 'Start the flight in Pegasus');
  if (open('connect')) items.push({ icon: toolOf('vpilot').icon, name: 'Connect', note: inBar });
  const nothingHolds = items.length === aside.length;
  const go = ready(s) && nothingHolds;
  const states = loadItems(loading).map((i) => i.state);
  // Loading still to come: listed instead of the push back it holds up.
  if (!now && nothingHolds && states.includes('notYet')) items.push({ icon: 'passengers', name: 'Fuel and boarding', note: 'In GSX' });
  if (!plan) return items;
  if (go) {
    items.push({ icon: 'off-blocks', name: 'Push back', note: 'When cleared, in the sim', when: plan.times.offBlocks ? formatTime(plan.times.offBlocks) : undefined, min: 'plan' });
    const next = place && !('cantTell' in place) ? place.next : null;
    if (next) items.push({ icon: 'waypoint', name: next.ident, note: 'First waypoint', when: `${formatNumber(next.distanceNm)} nm` });
    return items;
  }
  const off = offBlocksItem(plan, s.now);
  return [...items, ...(fresh.lost ? off.map(({ min: _, ...item }) => item) : off)];
}

export const fixItems = (place: RoutePlace): AheadItem[] => place.upcoming.map((fix) => ({
  icon: fix.ident === 'TOC' ? 'stage-cruise' : fix.ident === 'TOD' ? 'stage-descent' : 'waypoint',
  name: fix.ident === 'TOC' ? 'Top of climb' : fix.ident === 'TOD' ? 'Top of descent' : fix.ident,
  note: fix.altitudeFt === null ? 'On the plan route' : `Plan ${altitudeText(fix.altitudeFt, fix.altitudeFt)!.text}`,
  when: `${formatNumber(fix.distanceNm)} nm`, min: fix.minutes === null ? undefined : `${Math.round(fix.minutes)} min`,
}));

function inFlight(base: Screen, s: Snapshot, plan: Plan, fresh: Freshness, rate: Vital | null): Screen {
  const flight = s.flight!;
  const figures = flight.figures;
  const place = flight.place && !('cantTell' in flight.place) ? flight.place : null;
  const why = flight.place && 'cantTell' in flight.place ? flight.place.cantTell : "wayPoint can't place you on the plan route.";
  const routeMeasure = { source: 'Plan route and the sim\'s position', stale: false, method: METHOD_ROUTE };
  const fromRoute = (key: string, label: string, icon: string, distance: number | null, minutes: number | null, also?: string): Vital =>
    aged({
      ...planned(key, label, icon, distance === null ? null : [{ text: formatNumber(distance), unit: 'nm' }], plan, METHOD_ROUTE, {
        ...(distance === null && { flag: 'Not known' }),
        also: minutes === null ? also : `in ${Math.round(minutes)} min`, plan: distance === null ? why : undefined,
      }),
      measure: routeMeasure,
    }, fresh.stale, fresh.flag);
  /** A top's time is the large figure and its distance the small one. Without a distance it is passed, or isn't
   * in the plan, or the aircraft isn't placed: each says which. */
  const top = (
    key: string, label: string, icon: string, ident: string, distance: number | null, minutes: number | null, line?: string,
  ): Vital => {
    const vital = { ...planned(key, label, icon, null, plan, METHOD_ROUTE), flag: 'Not known', measure: routeMeasure };
    if (distance === null) {
      if (!place) return { ...vital, plan: why };
      if (!plan.fixes.some((f) => f.ident === ident)) return { ...vital, flag: 'Not on the plan', plan: `The plan has no ${label.toLowerCase()}.` };
      return aged({ ...vital, value: [{ text: 'Passed' }], words: true, state: 'ok', flag: undefined }, fresh.stale, fresh.flag);
    }
    const also = `${formatNumber(distance)} nm`;
    if (minutes === null) return { ...vital, also, plan: "The time can't be told at this speed." };
    return aged({
      ...vital, value: durationParts(minutes * 60000), state: 'ok', flag: undefined, also, plan: line,
    }, fresh.stale, fresh.flag);
  };
  /** The fuel the plan has at this point. A plan value never turns stale: How measured says the position is old. */
  const here = place?.planFuelHereKg ?? null;
  const fuelMeasure = {
    ...planMeasure(plan, `The plan's fuel at the last fix passed.${fresh.stale ? ' The position it is placed from is old.' : ''}`),
    stale: fresh.stale,
  };
  const [noFuel, noFuelHere] = place ? ['Not on the plan', 'The plan has no fuel figure here.'] : ['Not known', why];
  const fuelHere = (note?: string): AlsoRow => fuelRow('fuel', 'Fuel on board', here, note, noFuel);
  const landingFuel = fuelRow('landingFuel', 'Landing fuel', plan.landingFuelKg);
  const fuel = (): Vital => ({
    key: 'fuel', label: 'Fuel on board', icon: 'fuel', value: here === null ? null : [{ text: formatNumber(here), unit: 'kg' }],
    state: here === null ? 'unknown' : 'plan', flag: here === null ? noFuel : 'plan',
    plan: here === null ? noFuelHere : 'The plan at this point.', measure: fuelMeasure,
  });
  const fixes = place ? fixItems(place) : [];
  const next: AheadItem[] = fresh.stale ? fixes.map(({ min: _, ...item }) => item) : fixes;
  const ahead = { aheadList: next, ahead: next.length ? null : why };
  const { times } = plan;
  const withPlan = (key: string, line: string | undefined) => (v: Vital) => (v.key === key && line ? { ...v, plan: line } : v);

  switch (base.stage) {
    case 'taxiOut': {
      const off = figures.offBlocksAt;
      const out = times.offBlocks && times.takeOff ? Math.round((Date.parse(times.takeOff) - Date.parse(times.offBlocks)) / 60000) : null;
      return {
        ...base, ...ahead, title: 'Taxi out',
        vitals: base.vitals.map(withPlan('taxiTime', off && out !== null ? `Plan ${span(out)}.` : undefined)),
        also: { label: 'The plan', rows: planRows(plan) },
      };
    }
    case 'climb':
    case 'cruise':
    case 'descent': {
      const level = place?.plannedLevelFt ?? null;
      const shown = level === null ? null : altitudeText(level, level);
      const read = base.vitals
        .filter((v) => v.key !== 'flown')
        .map(withPlan('altitude', shown ? `Planned level here ${shown.text}${shown.unit ? ` ${shown.unit}` : ''}.` : undefined));
      const toGo = fromRoute('toGo', 'To go', 'route', place?.toGoNm ?? null, place?.toGoMinutes ?? null, planLine('Plan', times.landing));
      const rows = base.also && 'rows' in base.also ? base.also.rows : [];
      const listed = (vitals: Vital[], moved: (Vital | AlsoRow | undefined)[]) => ({
        label: base.also && 'rows' in base.also ? base.also.label : 'Also',
        rows: [
          ...moved.flatMap((v) => (!v || vitals.includes(v as Vital) ? [] : ['measure' in v ? asRow(v) : v])),
          ...rows,
        ],
      });
      const of = (key: string) => read.find((v) => v.key === key)!;
      // The planned level takes the altitude's line, where the rate stood: it gets its own place.
      const moving = shown ? rate : null;
      // The climb and cruise bands are drawn by their frames; what they leave out moves to the list beside them.
      if (base.stage === 'climb') {
        const about = place?.tocAbout ?? null;
        const top0 = plan.initialAltitudeFt === null ? null : altitudeText(plan.initialAltitudeFt, plan.initialAltitudeFt);
        const reached = top0 ? [top0.text, top0.unit].filter(Boolean).join(' ') : 'Top of climb';
        const line = !about ? undefined : times.topOfClimb
          ? `${reached} about ${formatTime(about)}, ${beside(about, times.topOfClimb)}.` : `${reached} about ${formatTime(about)}.`;
        const toc = top('toc', 'Top of climb', 'stage-cruise', 'TOC', place?.tocNm ?? null, place?.tocMinutes ?? null, line);
        const vitals = [of('altitude'), ...(moving ? [moving] : []), of('groundSpeed'), toc, of('wind')];
        return { ...base, ...ahead, title: 'Climbing', vitals, also: listed(vitals, [fuelHere('the plan here'), of('air'), toGo]) };
      }
      if (base.stage === 'cruise') {
        const about = place?.todAbout ?? null;
        const line = !about ? undefined
          : `About ${formatTime(about)}.${times.topOfDescent ? ` The plan said ${formatTime(times.topOfDescent)}.` : ''}`;
        const tod = top('tod', 'Top of descent', 'stage-descent', 'TOD', place?.todNm ?? null, place?.todMinutes ?? null, line);
        const vitals = [toGo, tod, of('altitude'), fuel()];
        return {
          ...base, ...ahead, title: 'In the air', vitals,
          also: listed(vitals, [moving ?? undefined, of('groundSpeed'), landingFuel, of('air')]),
        };
      }
      const vitals = [...read.filter((v) => v.key !== 'wind'), toGo];
      return { ...base, ...ahead, title: 'Descent', vitals, also: listed(vitals, [landingFuel, moving ?? undefined]) };
    }
    case 'approach': {
      const rows = base.also && 'rows' in base.also ? base.also.rows : [];
      return {
        ...base, ...ahead, title: 'Approach', vitals: base.vitals.filter((v) => v.key !== 'flown'),
        also: { label: 'Also', rows: [fuelHere(), ...rows] },
      };
    }
    case 'taxiIn': {
      const rows = base.also && 'rows' in base.also ? base.also.rows : [];
      const changed = rows.map((row) => {
        if (row.key === 'landed' && figures.landedAt) return { ...row, note: against(figures.landedAt, times.landing) };
        if (row.key === 'airTime' && times.takeOff && times.landing) {
          return { ...row, note: `Plan ${span(Math.round((Date.parse(times.landing) - Date.parse(times.takeOff)) / 60000))}` };
        }
        if (row.key === 'landingFuel') return fuelRow(row.key, row.label, plan.landingFuelKg);
        return row;
      });
      return { ...base, also: { label: 'Since landing', rows: changed } };
    }
    case 'onStand': {
      const block = times.offBlocks && times.onBlocks ? Math.round((Date.parse(times.onBlocks) - Date.parse(times.offBlocks)) / 60000) : null;
      const air = times.takeOff && times.landing ? Math.round((Date.parse(times.landing) - Date.parse(times.takeOff)) / 60000) : null;
      const burn = plan.blockFuelKg !== null && plan.landingFuelKg !== null ? plan.blockFuelKg - plan.landingFuelKg : null;
      return {
        ...base,
        vitals: base.vitals
          .map(withPlan('onBlocks', figures.onBlocksAt ? against(figures.onBlocksAt, times.onBlocks) : undefined))
          .map(withPlan('blockTime', figures.offBlocksAt && figures.onBlocksAt && block !== null ? `Plan ${span(block)}.` : undefined))
          .map(withPlan('airTime', figures.takeOffAt && figures.landedAt && air !== null ? `Plan ${span(air)}.` : undefined))
          .map((v) => (v.key === 'fuelUsed' && burn !== null ? {
            ...v, value: [{ text: formatNumber(burn), unit: 'kg' }], state: 'plan' as const, flag: 'plan', plan: 'The planned burn.',
            measure: planMeasure(plan, "The plan's block fuel minus its landing fuel."),
          } : v)),
      };
    }
    default:
      return base;
  }
}

const span = (minutes: number) => durationText(minutes * 60000);

/** A vital the band has no room for, as a row of the list beside it. */
function asRow(v: Vital): AlsoRow {
  const value = v.value?.map((t) => `${t.text}${t.unit ? ` ${t.unit}` : ''}`).join(' ');
  return { key: v.key, icon: v.icon, label: v.label, value: value ?? v.flag ?? 'Not known', note: v.also, state: v.state === 'stale' || v.state === 'plan' ? v.state : undefined };
}

export function planScreen(
  base: Screen, s: Snapshot, sim: { title: string } | null, fresh: Freshness, rate: Vital | null,
): Screen {
  const flight = s.flight!;
  const { plan, start, planRead } = flight;
  const { network } = flight;
  if (base.stage === 'prepare' && start) {
    const section = prepareSection(s);
    // A stored pick is exactly a departure time with the pilot as its source; without values, nothing of it is drawn.
    const values = flight.values;
    const picked: AlsoRow[] = values?.departureTime.source === 'pilot' && values.departureTime.value ? [
      { key: 'aircraft', icon: 'plane', label: 'Aircraft', value: values.registration.value ?? (isAirline(start.scenario) ? 'From your booking' : 'With the plan'), note: values.aircraftType.value ?? undefined },
      ...(isAirline(start.scenario) ? [] : [{ key: 'callsign', icon: 'id-card', label: 'Callsign', value: values.callsign.source === 'pilot' && values.callsign.value ? values.callsign.value : 'Left empty' }]),
      { key: 'departure', icon: 'clock', label: 'Departure', value: formatTime(values.departureTime.value) },
    ] : [];
    const typed: AlsoRow[] = [
      { key: 'from', icon: 'takeoff', label: 'From', value: start.from || 'From your booking' },
      { key: 'to', icon: 'landing', label: 'To', value: start.to ?? (isAirline(start.scenario) ? 'From your booking' : 'Left empty') },
      { key: 'scenario', icon: 'flows', label: 'Scenario', value: scenarioName(start.scenario) },
      ...picked,
      { key: 'start', icon: 'play', label: 'Start', value: formatTime(start.at) },
    ];
    const groups = !section || (section.kind === 'loading' && section.items.length === 1)
      ? [
        { title: 'Checks', icon: 'clipboard', rows: checkRows(s) },
        plan ? { title: 'The plan', icon: 'route', rows: [...statusRows(planRead?.status), ...planRows(plan)] } : { title: 'What you typed', icon: 'pencil', rows: typed },
      ]
      : null;
    const now = loadingNow(flight.loading);
    // With no ask: a silent sim says more than anything, then what GSX is doing.
    const bar = askQueue(s, sim).current || fresh.silent ? base.bar
      : now ? { icon: 'hourglass', text: `${now} in GSX. Answer its prompts in the sim; wayPoint sends nothing.` }
        : ready(s) ? { icon: 'stage-prepare', text: 'Push back when cleared. wayPoint follows from the aircraft.' }
          : { icon: 'plane', text: 'Nothing for you now. wayPoint tracks from engine start.' };
    return {
      ...base, title: start.from ? `Prepare at ${start.from}` : 'Prepare your flight', vitals: prepareVitals(base, s, fresh), section: section ?? undefined,
      also: groups ? { groups } : null, ahead: null, aheadList: prepareAhead(s, fresh), bar,
      card: network?.departure.icao ? airportCard(network, network.departure, true) : undefined,
    };
  }
  const screen = plan ? inFlight(base, s, plan, fresh, rate) : base;
  return network ? onNetwork(screen, s, network) : screen;
}

const flying = ['taxiOut', 'climb', 'cruise', 'descent', 'approach', 'taxiIn', 'onStand'];

/** What VATSIM's data puts on the screen of a flight under way. */
function onNetwork(screen: Screen, s: Snapshot, network: Network): Screen {
  if (!flying.includes(screen.stage)) return screen;
  const { departure, arrival } = network;
  const list = screen.also && 'rows' in screen.also ? screen.also : null;
  const rows = (more: (AlsoRow | null)[]): Screen['also'] => {
    const added = more.filter((row): row is AlsoRow => row !== null);
    return added.length ? { label: list?.label ?? 'Also', rows: [...(list?.rows ?? []), ...added] } : screen.also;
  };
  const card = arrival ? airportCard(network, arrival, false) : undefined;
  let { vitals, also } = screen;
  switch (screen.stage) {
    case 'taxiOut': {
      const code = network.squawk?.assigned;
      const sent = network.squawk?.sent;
      vitals = vitals.flatMap((v) => {
        if (v.key === 'runway') return [runwayVital(network, departure, true, 'Runway in use', 'taxi', s.now)];
        if (v.key !== 'squawk') return [v];
        // A silent feed can't say whether a code was assigned.
        if (network.state === 'unknown') {
          return [{
            key: 'squawk', label: 'Squawk', icon: 'radio', value: null, state: 'unknown' as const, flag: 'VATSIM not read', plan: why(network),
            measure: { source: 'VATSIM data', age: network.readAt ? formatAge(network.readAt, s.now) : undefined, stale: true, method: 'The feed is silent.' },
          }];
        }
        return code ? [{
          key: 'squawk', label: 'Squawk', icon: 'radio', value: [{ text: code }], state: 'ok' as const,
          plan: sent ? `The network sees ${sent}.` : undefined,
          measure: {
            source: 'VATSIM data', age: network.readAt ? formatAge(network.readAt, s.now) : undefined, stale: false,
            method: 'The code a controller assigned, and the one the network sees.',
          },
        }] : [];
      });
      also = rows(controllerRows(departure, network));
      break;
    }
    case 'climb':
      also = rows(controllerRows(departure, network));
      break;
    case 'cruise':
      also = rows([arrival && onlineRow(arrival, false, network)]);
      break;
    case 'descent':
    case 'approach': {
      if (!arrival) break;
      const runway = screen.stage === 'descent'
        ? runwayVital(network, arrival, false, `Runway at ${arrival.icao}`, 'descent', s.now)
        : runwayVital(network, arrival, false, 'Runway', 'approach', s.now);
      vitals = [...vitals.slice(0, 1), runway, ...vitals.slice(1)];
      if (screen.stage === 'descent') also = rows([onlineRow(arrival, true, network)]);
      break;
    }
  }
  const atc = ['taxiIn', 'onStand'].includes(screen.stage) ? [] : atcRows(s);
  return {
    ...screen, vitals, also, card, ...(atc.length > 0 && { aheadList: [...atc, ...(screen.aheadList ?? [])], atcMeasure: atcMeasure(s) }),
  };
}
