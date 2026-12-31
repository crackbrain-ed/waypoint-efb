// The pages as `npm run test:line` opens them in the real program, by the scene and the view of the gallery whose kept pictures they
// are held against. The data are those the scene was made from: they stand in the files of the views, and each scene's own test holds it to them.
//
// A new page: write its scene as every scene, then add one line to `pageViews` here: the snapshot, what the core answers when the page asks, and
// what is pressed. pageViews.test.ts names every scene with kept pictures that is missing. `npm run test:line -- --only <scene>` runs it alone.
import { readFileSync } from 'node:fs';
import type { LockState } from '../answer.ts';
import type { Insights, QuestionId, Snapshot } from '../state.ts';
import { aircraftViews } from './aircraftViews.ts';
import { airportsViews, directory } from './airportsViews.ts';
import { answerCases } from './answerCases.ts';
import { answerOf, givenTo, type AnswerCase } from './answerViews.ts';
import { approachViews, descentViews, type DescentCase } from './approachViews.ts';
import { beforeGets, beforeViews, FIRST, calledNames, type BeforeView } from './beforeViews.ts';
import { debriefViews, drawnViews, unreadViews, type DebriefView } from './debriefViews.ts';
import { eventsGets, eventsViews, lists, type EventsCase } from './eventsViews.ts';
import { atcCases } from './atcViews.ts';
import { eveningCases, eveningsViews } from './eveningsViews.ts';
import { faultView } from './faultViews.ts';
import { flightViews, goneError, minutesFor, pageOf, type FlightCase } from './flightViews.ts';
import { firstViews, QUESTION, ticked, type FirstView } from './firstViews.ts';
import { flowsViews, type FlowsView } from './flowsViews.ts';
import { focusViews, goalViews, newer, REFUSED } from './focusViews.ts';
import type { Modes } from './footViews.ts';
import { goViews, onFly } from './goViews.ts';
import { homeViews } from './homeViews.ts';
import { minutesOf, type Pressed } from './momentViews.ts';
import { landingCases, type LandingCase } from './landingViews.ts';
import { landed, last20Views } from './last20Views.ts';
import { airports, atFoot, historyAt, logbookViews, twenty, type LogbookView } from './logbookViews.ts';
import { lookViews, own, told as withLook, wall, type LookView } from './lookViews.ts';
import { moreViews, REPORTED, type MoreView } from './moreViews.ts';
import { passportViews } from './passportViews.ts';
import { planCases, type PlanCase } from './planViews.ts';
import { catalogueFor } from './plugins.ts';
import { sectionOf, settingsViews, type SettingsView } from './settingsViews.ts';
import { setViews, unknownSet, type SetCase } from './setViews.ts';
import { load, loadSetup } from './snapshots.ts';
import { eventsOf, stageViews } from './stageViews.ts';
import { interruptedViews, standing, type Standing } from './standingViews.ts';
import { yearViews, youViews } from './youViews.ts';

/** What is done on the page once it is there: a press by its selector, or by its words among several; in a row of Settings by the row's key. Or something is typed, or a file of so many bytes is put in, or it is only waited for. */
export type Press = string | { press: string; text?: string; row?: string; type?: string; bytes?: number } | { wait: string; text?: string } | { see: string };
/** An answer that is no plain data: refused, a picture of the gallery, or none at all. `Turns`: another one each time. */
export type Answer = { refuse: object; status: number } | { picture: string } | { turns: unknown[] } | 'waits' | 'gone' | object;
export interface Held {
  /** Null: the core has told nothing yet. */
  told: Snapshot | null;
  /** The core tells this once and is not heard again. */
  lost?: boolean;
  lock?: Partial<LockState>;
  /** What stands in the address behind the program's own. */
  at?: string;
  /** What the core answers, by the beginning of the address without `/api/`: the longest that fits. `/assets/name-*.svg` is a file of the page. What is not here the program answers itself, on its example flight; nothing else can be sent. */
  answers?: Record<string, Answer>;
  /** This browser's own choices. */
  keeps?: Record<string, string>;
  /** The page is there when this is. */
  until?: string;
  /** Pressed once. */
  presses?: Press[];
  /** Opens what lies over the page: pressed again where a window of another width has closed it. `anew`: on a page opened anew, for what a press has changed. */
  opens?: Press[];
  anew?: true;
  /** Where the page is scrolled to: its lower end, or what this finds, so many pixels under the upper edge; by a heading's words in Settings. `once`: a narrower window leaves it where it then is. */
  to?: 'foot' | { at?: string; heading?: string; gap: number; once?: boolean };
  /** Only these parts are held: what is behind them is not the scene's. */
  only?: string;
  /** Of those parts, one that always stands: without it the picture fails, also when a list beside it is right. */
  needs?: string;
  /** Parts of the page the scene does not have: they are not drawn. */
  hides?: string;
  /** The scene has the flat ground of the theme where the page has the sky of the hour. The sky is held in the scenes of the flight. */
  flat?: true;
  /** The picture of the gallery that stands for each picture to choose from. */
  tiles?: string[];
  /** Words that change with each release, and what the scene has for them. */
  says?: [string, string][];
  /** The version of the page for the tablet in the sim. */
  tablet?: true;
  /** One tall window for the whole page. */
  whole?: true;
}
type Views = Record<string, () => Held>;
const each = <T>(views: Record<string, T>, held: (view: T, name: string) => Held): Views => Object.fromEntries(Object.entries(views).map(([name, view]) => [name, () => held(view, name)]));
const some = (views: Views, names: readonly string[]): Views => Object.fromEntries(names.map((name) => [name, views[name]]));
/** The page stands at its beginning: a press on a small screen may have moved it. */
const TOP = { at: 'main > h1', gap: 9999 };
const OPEN = '.wl-popover, .wl-bottom-sheet, .wl-dialog, .wl-toast', more = '.wl-header__more button';
const namesOf = (all: { icao: string }[]) => Object.fromEntries(all.map((a) => [a.icao, a]));

/** A stage of a flight. How each airport is told is this browser's own choice. */
const stage = (scene: string, make: () => [Snapshot, boolean, Modes?]) => (): Held => {
  const [told, lost, modes = {}] = make();
  // A line that lost the core before it was drawn has no part that has just changed: the page is left and opened again.
  return { told, lost, answers: { events: eventsOf(scene, told) }, until: '.wl-line', presses: lost ? [place('Settings'), { wait: '.wl-page-settings' }, place('Fly'), { wait: '.wl-line' }] : undefined, keeps: { 'wl-weather-from': modes.from ?? 'brief', 'wl-weather-to': modes.to ?? 'brief' } };
};
const stages = Object.fromEntries(Object.entries(stageViews).map(([scene, views]) => [scene, Object.fromEntries(Object.entries(views).map(([view, make]) => [view, stage(scene, make)]))])) as Record<keyof typeof stageViews, Views>;
const listOf = (view: () => Held, press: string): (() => Held) => () => ({ ...view(), opens: [press] });
const valueList = (wire: string) => `[data-press="more.value"][data-v="${wire}"]`;

/** The page before a flight. */
export const beforeOne = (view: BeforeView): Held => {
  // A core that can read the airline's lists, as the page is drawn in its tests.
  const says = beforeGets(view), typed = view.where ?? '', told: Snapshot = { ...view.snapshot, lists: { version: 'v1', at: null } }, names = calledNames(view), { found } = view.snapshot;
  return {
    // While wayPoint looks for a booking nothing is chosen: the places it looks at stand there without the boxes.
    told, lock: { here: view.device ? 'device' : 'pc' }, until: found && !found.rows.length ? '.wl-step-note__row' : '.wl-select-box',
    answers: { ...(names && { 'plugins?with=page': names }), 'airline/': view.lists!, events: says['/api/events']() as object, setup: view.setup, 'sessions/check': told, 'airports/names': says['/api/airports/names?XEXA,XEXB,XEXC,XEXD,XEXE']() as object, 'airports?': says[`/api/airports?q=${typed}`]() as object, 'simbrief/profiles': says['/api/simbrief/profiles']() as object },
    // Which flights come first is pressed in the list, and stays as the list closes: it is opened again as it is in the gallery.
    presses: view.first ? [`.wl-select-box[data-press="${view.open}"]`, { press: '[data-press="fly.events.first"]', text: FIRST[view.first] }, '.wl-scrim'] : view.where ? [{ press: '[data-press="fly.pick.where"]', type: view.where }] : view.press ? [`[data-press="${view.press}"]`] : undefined, opens: view.open ? [`.wl-select-box[data-press="${view.open}"]`] : undefined,
  };
};

const isOff = (view: BeforeView): boolean => !!view.snapshot.needs && Object.values(view.snapshot.needs).some((needs) => needs?.includes('vamsys'));
/** The page of the events: by its link before a flight, during one by its address. */
const eventsOne = (one: EventsCase): Held => {
  const view = one.before, base = beforeOne(view), says = eventsGets(one), told: Snapshot = one.flight ? { ...one.flight, lists: { version: 'v1', at: null } } : base.told!;
  return {
    ...base, told, flat: true, until: one.flight ? '.wl-page-events' : '.wl-select-box', at: one.flight ? `&p=events&key=${one.picked}` : undefined,
    answers: { ...base.answers, 'airline/': lists(one), events: one.events === 'reading' ? 'waits' : one.events === 'gone' ? { refuse: { error: { code: 'x', message: 'no answer' } }, status: 500 } : one.events, 'sessions/check': told, 'airports/names': says[`/api/airports/names?${directory.map((a) => a.icao).join()}`]() as object },
    // The flight is chosen once the airline's list is read. Before that the link leads to the page without one. Signed out, only its box says it. With the airline off nothing of a flight stands there, only that it is off.
    presses: one.flight ? undefined : [view.snapshot.sessions?.vamsys === 'signedOut' ? { wait: '.wl-select-box__value', text: 'XAMPLE1' }
      : { wait: isOff(view) ? '[data-v="plg.need"]' : '[data-v="pre.set"]' }, '[data-press="evt.open"]:not(.wl-event-line)', { wait: '.wl-page-events' }, ...(one.press ?? []).map(([press, text]) => ({ press: `[data-press="${press}"]`, text }))],
  };
};

/** The Logbook on one of its tabs, by the tab's name in the address. */
/** What the top of Insights asks for of its last flight. */
const topOf = (insights: LogbookView['insights'], { minutes, page }: Pick<LogbookView, 'minutes' | 'page'>): Record<string, Answer> => {
  if (typeof insights !== 'object' || 'refused' in insights || !insights.last) return {};
  const at = `insights/flight/${insights.last.id}`, of = (one: object | 'reading') => (one === 'reading' ? 'waits' : 'refused' in one ? { refuse: { error: { code: 'x', message: one.refused } }, status: 500 } : one);
  return { [at]: of(page ?? pageOf(insights)!), [`${at}/moments`]: of(minutes ?? minutesOf(insights)) } as Record<string, Answer>;
};
const pressesOf = (wire: string, { value, part }: Pressed = {}): Partial<Held> => (value || part ? { presses: [...(value ? [`[data-press="${wire}.value"][value="${value}"]`] : []), ...(part ? [`[data-press="${wire}.part"][value="${part}"]`] : [])] } : {});
const book = (tab: string, { told, insights, history, ...given }: LogbookView, held: Partial<Held> = {}, more: Record<string, Answer> = {}): Held => ({
  told, at: `&p=logbook&tab=${tab}`, flat: true, until: '[role="tabpanel"] > :not(:empty)', ...held,
  answers: { history, insights: insights === 'reading' ? 'waits' : 'refused' in insights ? { refuse: { error: { code: 'x', message: insights.refused } }, status: 500 } : insights, 'airports/names': namesOf(airports), ...topOf(insights, given), ...more },
});
/** What the core gives the page of a question. */
const answerPage = (insights: Insights, id: QuestionId, page: object | null): Record<string, Answer> => ({ 'insights/answer/': { ...answerOf(insights, id), page }, [`insights/answer/${id}/seen`]: { id, type: null, at: insights.now } });
const flown = (insights: LogbookView['insights']): LogbookView => ({ told: load('vatsim-cruise'), insights, history: historyAt() });
/** The scene has some of the parts of Insights, by the ids of their headings. */
const parts = (...ids: string[]) => ({ until: `#${ids[0]}`, hides: `.wl-page-logbook__part > :not(.wl-page-logbook), .wl-page-logbook > :not(:has(${ids.map((id) => `#${id}`).join(', ')}))` });
/** The whole page from further down. */
const down = (views: Views, all: Record<string, [view: string, to: Held['to']]>): Views => ({ ...views, ...Object.fromEntries(Object.entries(all).map(([name, [view, to]]) => [name, () => ({ ...views[view](), to })])) });

const debrief = ({ told, debrief: d, own }: DebriefView): Held => (own
  ? { told, until: '.wl-app-shell__below', answers: { 'flights/': d, 'airports/names': namesOf(airports) } }
  : { ...book('Insights', { told, insights: twenty({}), history: historyAt() }, { flat: undefined, presses: ['[data-press="ins.last.open"]', { wait: '.wl-app-shell__below' }] }, { 'flights/': d }) });
const debriefs = {
  ...each(some(debriefViews as never, drawnViews) as never as typeof debriefViews, (make) => debrief(make())),
  // The program refuses the reading, and its words are the reason.
  ...each(unreadViews, (make): Held => { const { told, unread } = make(); return { told, until: '.wl-sentence[data-tone="failed"]', answers: { 'flights/': { refuse: { error: { code: 'x', message: unread } }, status: 500 }, 'airports/names': namesOf(airports) } }; }),
};

/** The questions before the one of the view are gone through without an answer. */
const first = ({ snapshot, view, catalogue, device, at, app }: FirstView): Held => {
  const now = { ...view, version: 'v1' }, all = Object.values(QUESTION), past = all.slice(1, Object.keys(QUESTION).indexOf(at) + 1);
  return {
    told: snapshot, flat: true, lock: { here: device ? 'device' : 'pc', pinSet: false }, until: '.wl-page-first__question',
    answers: { 'setup/tools': { ...ticked(now), scenarios: now.scenarios }, setup: at === 'apps' ? now : { ...ticked(now), version: 'v1' }, 'plugins?with=page': catalogue, 'insights/history': historyAt(), insights: { imported: null, now: '2026-01-10T10:00:00Z' } },
    presses: [...past.flatMap((text): Press[] => ['.wl-page-first__next button', { wait: '.wl-page-first__title', text }]), ...(app ? [`[data-opens="${app}"]`] : [])],
  };
};

const flows = ({ snapshot, view, catalogue, device, scenario, step, app, found }: FlowsView): Held => ({
  told: { ...snapshot, setup: { ...snapshot.setup, featured: scenario } }, flat: true, lock: { here: device ? 'device' : 'pc' }, until: '.wl-nav-rail',
  answers: { 'setup': view, 'plugins?with=page': catalogue, ...(found && { 'apps/choices?from=installed': { apps: found } }) },
  presses: [place('Flows'), ...(step ? [`[data-step="${step}"] [data-press="flows.step.open"]`] : [{ wait: '.wl-step-list__step' }]), ...(app ? [`[data-opens="${app}"]`] : []), ...(found ? ['[data-press="flows.add.open"]'] : [])],
  to: step || app ? { at: app ? `[data-opens="${app}"]` : `[data-step="${step}"]`, gap: 24, once: true } : undefined,
});
function place(name: string): Press { return { press: '.wl-nav-rail__place', text: name }; }
/** A section of Settings, from its list. */
function section(name: string | undefined): Press[] { return name ? [{ press: '.wl-sections__entry', text: name }] : []; }

const { VERSION, BUILD } = Object.fromEntries([...readFileSync(new URL('../version.ts', import.meta.url), 'utf8').matchAll(/const (\w+) = '?([^';]+)/g)].map(([, name, value]) => [name, value]));
/** The rows of Settings, with the example pictures of the gallery for those that ship. */
const settings = ({ snapshot, view, catalogue, device, opens, to, others }: SettingsView): Held => ({
  told: snapshot, flat: true, lock: { here: device ? 'device' : 'pc', pinSet: others.pin.pinSet }, until: '.wl-nav-rail',
  answers: { 'setup/notifications/sim': others.notify, 'settings/phone': others.phone, 'settings/pin': others.pin, backup: others.backup, tablet: others.tablet, reset: others.reset, setup: view, 'plugins?with=page': catalogue },
  presses: [place('Settings'), { wait: '[data-press^="plg."]' }, ...section(sectionOf(to)), ...opens.map(([row, press, text]) => ({ press: `[data-press="${press}"]`, ...(press !== 'acct.where' && { row }), text }))],
  // The lines about wayPoint itself have a scene of their own (standing).
  hides: '.wl-banner', to: to === undefined || to === sectionOf(to) ? undefined : { heading: to, gap: 24 }, tiles: ['evening'], says: [[`${VERSION}, build ${BUILD}`, 'x.y.z, build 1'], [`You have ${VERSION}.`, 'You have 1.1.0.']],
});
/** The picture of the gallery for each of those to choose from: `picture` for the chosen one, the four in turn for the others. */
const TURNS = ['bright', 'dark', 'evening', 'morning'];
const look = ({ look: chosen, picture, device, says, waits = [] }: LookView): Held => {
  const snapshot = withLook(load('vatsim-cruise'), chosen), view = { ...loadSetup('done'), callMe: device ? undefined : null, chartsButton: true, wallpaper: wall(chosen) } as ReturnType<typeof loadSetup>;
  const pictures = Object.fromEntries((chosen.own ?? []).flatMap((id, i): [string, Answer][] => {
    const shown = id === chosen.picture ? picture! : TURNS[(i + 2) % 4];
    return waits.includes(id) ? [[`wallpapers/${id}`, 'waits']] : [[`wallpapers/${id}`, { picture: shown }]];
  }));
  // The scene has a picture of the gallery for one that ships, and no aircraft in it.
  const ships = chosen.picture && picture && !chosen.own ? { [`/assets/${chosen.picture}-*.svg`]: { picture }, [`/assets/${chosen.picture}-*.js`]: 'gone' as const } : {};
  return {
    told: snapshot, lock: { here: device ? 'device' : 'pc' }, until: '.wl-nav-rail', answers: { ...ships, ...pictures, setup: view, 'plugins?with=page': catalogueFor(view, snapshot.sessions, device) },
    presses: [place('Settings'), { wait: '[data-press^="plg."]' }, ...section('Look'), ...(says ? [{ press: 'input[type="file"]', bytes: 21 * 1024 * 1024 }] : [])], tiles: TURNS,
    hides: '.wl-app-shell .wl-banner',
  };
};

/** A page over a picture of the gallery, as an own one, with the slider at its highest (strength 40). */
const behind = (held: Held, picture: string): Held => ({
  ...held, told: withLook(held.told!, { picture: own(1), own: [own(1)], strength: 40, showAircraft: false }), flat: undefined, answers: { ...held.answers, [`wallpapers/${own(1)}`]: { picture } },
});

const REPORT = [place('Settings'), { press: '[data-press="report.open"]', text: 'Report a problem' }];
const report = (...then: Press[]): (() => Held) => () => ({
  told: load('start-empty'), flat: true, hides: 'main > *', until: '.wl-nav-rail', only: OPEN, answers: { 'report/facts': JSON.parse(readFileSync(new URL('../../../../tests/fixtures/report/facts.json', import.meta.url), 'utf8')) },
  presses: [...REPORT, { wait: '[data-press="report.remove"]' }, { press: '.wl-dialog input', type: REPORTED.title }, { press: '.wl-dialog textarea', type: REPORTED.text }, ...then],
});
const over = ({ told, pinSet, then = [], refusal }: MoreView): Held => ({
  told: told(), flat: true, hides: 'main > *, .wl-app-shell .wl-banner', lock: { pinSet }, until: '.wl-nav-rail', only: OPEN, answers: refusal ? { 'flights/': { refuse: refusal, status: 409 } } : undefined,
  opens: [more, ...then.map((id) => `:is(.wl-popover, .wl-bottom-sheet, .wl-dialog) [data-press="${id}"]`)],
});

/** Any page has the lines in the head they share; what is new about wayPoint only the page before a flight says whole. */
const line = ({ told, lost, place: here = 'pc', opens }: Standing): Held => ({
  ...beforeOne({ ...beforeViews.first(), snapshot: told }), flat: true, hides: 'main > *', lost, lock: { here }, until: '.wl-header', only: `.wl-app-shell .wl-banner, ${OPEN}`, needs: opens === 'head.time' ? undefined : '.wl-app-shell .wl-banner', opens: opens ? [`[data-press="${opens}"]`] : undefined, says: [[VERSION, '1.1.0']],
});

export const pageViews: Record<string, Views> = {
  ...stages,
  'cruise-list': { stage: listOf(stages.cruise.flying, valueList('air.togo')), wind: listOf(stages.cruise.flying, valueList('air.wind')) },
  // On a phone Off blocks, Taxi out and Take-off lie so close that each one's list leads to the others.
  'stages-list': { '': listOf(stages.stages.climb, '[data-press="more.stop"][aria-label^="Top of climb"]'), crowd: listOf(stages.stages.stand, '[data-press="more.stop"][aria-label^="Off blocks"]') },
  'carried-list': {
    plan: listOf(stages.carried.stand, valueList('std.off')), departure: listOf(stages.carried.stand, '[data-press="wx.more"]'),
    warnings: listOf(stages.carried.warnings, valueList('air.togo')), unread: listOf(stages.carried.unread, valueList('air.togo')),
  },
  'whole-flight': { cruise: listOf(stages.cruise.flying, '[data-press="line.whole"][value="leg"]'), taxi: listOf(stages.stages.taxiOut, '[data-press="line.whole"][value="leg"]'), stop: () => ({ ...debriefs.done(), opens: ['[data-press="more.stop"][data-stop="on"]'] }) },
  'foot-list': { '': listOf(stages.foot.whole, '[data-press="wx.more"]') },
  'emergency-list': { '': listOf(stages.emergency.small, valueList('emg.near')) },
  // The last flights are under the first screen: their picture is of the page scrolled to its end.
  before: each(beforeViews as Record<string, () => BeforeView>, (make, name) => ({ ...beforeOne(make()), ...(name === 'recent' && { to: 'foot' as const }) })),
  'before-narrow': { eventsJump: () => beforeOne(beforeViews.eventsJump()) },
  events: each(eventsViews as Record<string, () => EventsCase>, (make) => eventsOne(make())),
  debrief: debriefs,
  'debrief-whole': each(some(debriefs, ['done', 'cleared', 'first', 'unrecorded']), (make) => ({ ...make(), whole: true })),
  logbook: each(logbookViews as Record<string, () => LogbookView>, (make, name) => {
    const view = make();
    return book('Flights', view, { ...(atFoot.includes(name) && { to: 'foot' }), ...(name === 'list' && { to: { at: '#flights', gap: 0 } }), ...(view.asks && { presses: [{ press: 'button', text: 'Remove the imported history' }] }) });
  }),
  insights: each(homeViews as Record<string, () => LogbookView>, (make) => { const one = make(); return book('Insights', one, pressesOf('ins.last', one.pressed)); }),
  'insights-answers': each(some(homeViews as never, ['last', 'one flight', 'three', 'new type', 'two types', 'fast', 'waiting', 'without a G', 'no plan', 'unread', 'odd']) as never as Record<string, () => LogbookView>, (make) => book('Insights', flown(make().insights), parts('answers'))),
  // What a question draws under its answer has scenes of its own.
  'insights-answer': each(answerCases, (make) => {
    const one: AnswerCase = make(), { insights, id, page, sub = {} } = one, now = givenTo(one);
    return book(`Insights&q=${id}${Object.entries(sub).map(([name, value]) => `&${name}=${value}`).join('')}`, flown(insights), { until: '#answer', hides: ':is(section:has(#approach), section:has(#approach) + *)' }, { 'insights/approaches': 'waits', 'insights/answer/': page === 'reading' ? 'waits' : page === 'there' ? now : page === 'unknown' ? { refuse: { error: { code: 'unknown-choice', message: 'x' } }, status: 400 } : { refuse: { error: { code: 'x', message: page.refused } }, status: 500 }, [`insights/answer/${id}/seen`]: { id, type: null, at: insights.now } });
  }),
  'insights-evening': down({
    ...each(eveningCases, (make) => { const { insights, given } = make(); return book('Insights&q=evening', flown(insights), { until: '[data-v="ev.steps"]' }, { 'insights/answer/': given, 'insights/answer/evening/seen': { id: 'evening', type: null, at: insights.now } }); }),
    ...each(atcCases, (make) => { const { insights, given } = make(); return book('Insights&q=atc', flown(insights), { until: '[data-v="ins.atc.flights"]' }, { 'insights/answer/': given, 'insights/answer/atc/seen': { id: 'atc', type: null, at: insights.now } }); }),
  }, { 'evening foot': ['evening', 'foot'], 'atc foot': ['atc', 'foot'] }),
  'insights-plan': down(each(planCases as Record<string, () => PlanCase>, (make) => {
    const { insights, id, given, flight = 'reading' } = make(), first = { plan: '[data-v="ins.plan.spread"]', told: flight === 'reading' || 'refused' in flight ? '#told-weather' : '[data-v="ins.told.wind"]', route: '[data-v="ins.route.flights"]' };
    return book(`Insights&q=${id}`, flown(insights), { until: first[id] }, {
      'insights/answer/': given, [`insights/answer/${id}/seen`]: { id, type: null, at: insights.now },
      // By its id: the page at the top of Insights has its own answer for the same flight.
      [`insights/flight/${insights.logbook[0].id}`]: flight === 'reading' ? 'waits' : 'refused' in flight ? { refuse: { error: { code: 'x', message: flight.refused } }, status: 500 } : flight,
    });
  }), { 'plan foot': ['plan', 'foot'], 'told foot': ['told', 'foot'], 'told mixed foot': ['told mixed', 'foot'] }),
  'insights-descent': each(descentViews as Record<string, () => DescentCase>, (make) => {
    const { insights, page } = make();
    return book('Insights&q=descent', flown(insights), { until: '#descent' }, answerPage(insights, 'descent', page));
  }),
  'insights-landings': down(each(landingCases as Record<string, () => LandingCase>, (make) => {
    const { insights, id, given } = make();
    return book(`Insights&q=${id}`, flown(insights), { until: '.wl-page-insights__landings' }, { 'insights/answer/': given, [`insights/answer/${id}/seen`]: { id, type: null, at: insights.now } });
  }), { 'touchdown foot': ['touchdown', 'foot'], 'wind foot': ['wind', 'foot'], 'night foot': ['night', 'foot'] }),
  'insights-last20': each(some(last20Views, landed), (make) => book('Flights', flown(make()), { until: '#last-20', hides: '.wl-page-logbook__part > :not(:has(#last-20))' })),
  'insights-focus': {
    ...each(focusViews as Record<string, () => ReturnType<typeof focusViews.named>>, (make) => book('Insights', flown(make()), parts('focus'))),
    ...each(goalViews, ({ view, first: goal, stale }) => {
      const now = view();
      return { ...book('Insights', flown(now), {
        until: '[role="tabpanel"] > :not(:empty)', hides: '[data-v="log.waiting"]', presses: ['[data-press="ins.focus.change"]', { wait: '#goal' }, ...(goal ? ['[data-press="ins.goals.first"][value="rate"]'] : []), ...(stale ? ['[data-press="ins.goals.save"]', { wait: '.wl-page-insights-focus__form .wl-sentence' }] : [])], ...(stale && { anew: true, to: TOP }),
      }, stale && { 'insights/goals': { refuse: { error: { code: 'coaching-changed', message: REFUSED } }, status: 409 }, insights: { turns: [now, { ...now, coaching: newer(now) }] } }) };
    }),
  },
  'insights-go': each(goViews as Record<string, () => LogbookView['insights']>, (make) => book('Insights', onFly(make()), parts('go'))),
  'insights-fault': { '': () => book('Insights', faultView(), { until: '[data-v="page.part"]', hides: '.wl-page-logbook__part > :not(.wl-page-logbook), .wl-page-logbook > :not(:has(#answers, [data-v="page.part"]))' }, { 'page/fault': {} }) },
  'insights-passport': each(passportViews, (make) => book('Evenings', flown(make()), parts('rhythm'))),
  'insights-approach': down(each(approachViews as Record<string, () => ReturnType<(typeof approachViews)['ten']>>, (make) => {
    const { insights, approaches, page, asked } = make(), given = answerPage(insights, 'stable', page);
    return book(asked ? `Insights&q=stable&range=${asked.range}&split=${asked.split!.by}` : 'Approach', flown(insights), { until: '#approach' }, { ...given, ...(asked && { 'insights/answer/': { ...given['insights/answer/'] as object, asked } }), 'insights/approaches': typeof approaches === 'string' ? 'waits' : 'refused' in approaches ? { refuse: { error: { code: 'x', message: approaches.refused } }, status: 500 } : approaches });
  }), { foot: ['usual', 'foot'], 'all lanes': ['all', { at: '#approach', gap: 0 }], 'all gates': ['all', { at: '#approach-gates', gap: 0 }], 'all foot': ['all', 'foot'] }),
  'insights-flight': down(each(flightViews as Record<string, () => FlightCase>, (make) => {
    const one = make(), { insights, id, page, debrief: d, other, atBeside } = one, refused = (message: string, code = 'x', status = 500) => ({ refuse: { error: { code, message } }, status });
    const minutes = minutesFor(one), of = (one: FlightCase['page'] | typeof minutes) => (one === 'reading' ? 'waits' as const : one === 'gone' ? refused(goneError().message, 'no-flight', 404) : 'refused' in one ? refused(one.refused) : one);
    const first = typeof page === 'object' && 'beside' in page && [...page.beside.sameRoute, ...page.beside.sameLanding][0]?.id === other?.id;
    const chosen = atBeside && other && { ...(!first && { presses: [{ see: '.wl-select-box[data-press="fl.beside.pick"]' }, '.wl-select-box[data-press="fl.beside.pick"]', `[role="option"][id$="-${other.id}"]`, { wait: '[data-press="fl.beside.open"]' }] }), to: { at: '#beside', gap: 0 } };
    return book(`Flights&flight=${id}`, flown(insights), { until: '#flight', ...chosen, ...pressesOf('fl', one.pressed) }, { 'insights/flight/': of(page), [`insights/flight/${id}`]: of(page), [`insights/flight/${id}/moments`]: of(minutes), ...(other && { [`insights/flight/${other.id}`]: of(other.page) }), 'flights/': d ?? refused('x') });
  }), { below: ['last', { at: '#flight-told', gap: 0 }], foot: ['last', 'foot'], 'older below': ['older', { at: '#flight-told', gap: 0 }], ...Object.fromEntries(['value opened', 'part opened', 'in the air', 'no minutes'].map((name) => [`${name} below`, [name, { at: '[data-v="fl.profile"]', gap: 0 }] as [string, Held['to']]])) }),
  'insights-set': down(each(setViews as Record<string, () => SetCase>, (make) => {
    const { insights, set, view } = make(), refused = (message: string, code = 'x', status = 500) => ({ refuse: { error: { code, message } }, status });
    return book(`Flights&set=${encodeURIComponent(set)}`, flown(insights), { until: '#set' }, { 'insights/set': view === 'reading' ? 'waits' : view === 'unknown' ? refused(unknownSet().message, 'unknown-set', 400) : 'refused' in view ? refused(view.refused) : view });
  }), { list: ['late', { at: '#flights', gap: 0 }] }),
  'insights-you': down({ ...each(youViews, (make) => book('You', flown(make()))), ...each(yearViews, (make) => book('You', flown(make()), { presses: ['[data-press="you.year"]', { wait: '#year' }] })) }, { years: ['no import', { at: '#story', gap: 0 }], 'year foot': ['year', { at: '#year-lines', gap: 0 }], marks: ['full', { at: '#marks', gap: 0 }], charts: ['full', { at: '#hours', gap: 0 }], foot: ['full', { at: '#muted', gap: 0 }] }),
  'insights-aircraft': down(each(aircraftViews as Record<string, () => { insights: ReturnType<typeof aircraftViews.full>['insights']; code?: string }>, (make) => {
    const { insights, code } = make(), row = insights.types.findIndex((t) => t.key === code);
    return book(code ? `Aircraft&key=${code}` : 'Aircraft', flown(insights), code === '' ? { presses: [`:nth-child(${row + 1} of :has([data-press="ac.open"])) [data-press="ac.open"]`] } : {});
  }), { foot: ['full', 'foot'], 'type foot': ['type', 'foot'] }),
  'insights-airports': down(each(airportsViews as Record<string, () => { view: ReturnType<typeof airportsViews.full>['view']; code?: string }>, (make) => {
    const { view, code } = make();
    return { ...book(code ? `Airports&key=${code}` : 'Airports', flown(view), {}), answers: { history: historyAt(), insights: view, 'airports/names': namesOf(directory) } };
  }), { foot: ['full', 'foot'], 'airport foot': ['airport', 'foot'] }),
  'insights-evenings': down(each(eveningsViews, (make) => book('Evenings', flown(make()))), { foot: ['full', 'foot'] }),
  first: each(firstViews, (make) => first(make())),
  flows: each(flowsViews, (make) => flows(make())),
  settings: each(settingsViews, (make) => settings(make())),
  look: each(lookViews, look),
  behind: {
    'before-bright': () => behind(stages.dispatch.plan(), 'bright'), 'cruise-busy': () => behind(stages.cruise.flying(), 'busy'),
    'insights-dark': () => behind(book('Insights', homeViews.last() as LogbookView), 'dark'),
  },
  around: { ...each(moreViews, over), report: report(), opened: report('.wl-dialog [data-press="report.site"]'), toast: report('.wl-dialog [data-press="report.site"]', '.wl-dialog [data-press="report.copy"]', '.wl-dialog__actions [data-press="report.close"]'),
    // The tablet asks before it opens a window on the PC, and its report is written there.
    question: () => ({ ...over({ told: () => load('vatsim-cruise'), pinSet: true, then: ['more.charts'] }), lock: { here: 'device', pinSet: true }, tablet: true }),
    'report-tablet': () => ({ ...report()(), lock: { here: 'device' }, tablet: true, presses: [...REPORT, { wait: '.wl-dialog' }] }),
  },
  standing: each(standing, line),
  resume: each(interruptedViews as Record<string, { told: Parameters<typeof load>[0]; lost?: boolean; opens?: string }>, ({ told, lost, opens }) => ({
    told: load(told), lost, flat: true, until: '.wl-line', opens: opens ? [`[data-press="${opens}"]`] : undefined,
    // Behind its question the scene has no buttons.
    ...(opens === 'int.ask' && { only: OPEN }),
  })),
  'no-answer': { '': () => ({ told: null, flat: true, answers: { lock: 'gone' }, until: '.wl-sentence' }) },
};

/** Scenes, a folder of them, or views of one, that have kept pictures and are not held against the program, each with its reason. */
export const notHeld: Record<string, string | Record<string, string>> = {
  themes: 'The scenes of the pages once more, under a sunset, by day and at night, which no core tells for all of them. Each page is held in its own scene, in every theme of the run.',
  weather: 'Every kind of weather on one sample flight, which no core tells at once. What the program draws of it is held in light, foot and stages.',
  'start-picture': 'The picture before the page is there, which no style of a page reaches. npm run test:start holds the built one.',
  words: 'The good texts of wording.md, each alone on its component. No page shows them so.',
  behind: { 'settings-busy': 'The scene has a sky under the picture, and Settings without a flight has none. Settings over a picture is held in look.' },
  around: { closed: 'Only the frame before anything is open; it is held around every page.' },
  going: { unknown: 'It comes only after a code is typed that no airport has, and the run types nothing. The same question without it is held here.' },
};

/** The kept pictures of a scene by its views, from the names of their files. The still ones are the gallery's own: here the page moves. */
export function keptOf(files: readonly string[]): Map<string, { name: string; size: [number, number]; theme: string }[]> {
  const all = new Map<string, { name: string; size: [number, number]; theme: string }[]>();
  for (const file of files) {
    const [, view = '', width, height, theme] = /^(?:(.*)-)?(\d+)x(\d+)-(dark|light)\.png$/.exec(file) ?? [];
    if (theme) all.set(view, [...all.get(view) ?? [], { name: file.slice(0, -4), size: [Number(width), Number(height)], theme }]);
  }
  return all;
}
