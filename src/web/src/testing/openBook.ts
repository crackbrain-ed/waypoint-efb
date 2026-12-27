// The Logbook under jsdom, open on the tabs that have more than a press: what they are drawn from stands in the files of their views, which need no page.
import type { InsightsCalls } from '../book.ts';
import type { Answer, ApproachesView, Asked, FlightSetView, Insights } from '../state.ts';
import type { AircraftView } from './aircraftViews.ts';
import { directory, type AirportsCase } from './airportsViews.ts';
import { openAnswer } from './answerPages.ts';
import type { ApproachCase, DescentCase } from './approachViews.ts';
import { act, document, source, window, type Page } from './dom.ts';
import { flightCalls, type FlightCase } from './flightViews.ts';
import { openLogbook, settle } from './logbook.ts';
import { historyAt } from './logbookViews.ts';
import { unknownSet, type SetCase } from './setViews.ts';
import { load } from './snapshots.ts';
import { pressTop } from './topScene.ts';

const { answerParts } = await source('/src/pages/logbook/answerPart.ts') as typeof import('../pages/logbook/answerPart.ts');
const { airportNames } = await source('/src/airports.ts') as typeof import('../airports.ts');

/** The Logbook on the tab, or on the page of the type. */
export async function openAircraft({ insights, code }: AircraftView, options = {}) {
  const line = await openLogbook({ told: load('vatsim-cruise'), insights, history: historyAt() }, 'Aircraft', options), { page } = line;
  // A drawing is a file of its own.
  const drawn = async () => { for (const end = Date.now() + 20_000; Date.now() < end && page.all('.wl-page-insights-aircraft__plane:empty').length;) await settle(); };
  await drawn();
  if (code !== undefined) { const row = page.all('[data-press="ac.open"]')[insights.types.findIndex((t) => t.key === code)] as HTMLElement; row.focus(); page.click(row); for (const end = Date.now() + 20_000; Date.now() < end && !page.all('#one-type').length;) await settle(); await drawn(); }
  return line;
}

/** The page open on Airports, or on one airport by the arrow of its row. */
export async function openAirports({ view, code }: AirportsCase, options: Parameters<typeof openLogbook>[2] = {}) {
  const line = await openLogbook({ told: load('vatsim-cruise'), insights: view, history: historyAt() }, 'Airports', options), { page } = line;
  act(() => directory.forEach((a) => airportNames.put(a)));
  if (code !== undefined) {
    if (page.all('[data-press="ap.all"]').length) page.click(page.find('[data-press="ap.all"]'));
    page.click(page.find(`[data-press="ap.open"][aria-label="Open ${code}"]`));
    for (let i = 0; i < 3; i++) await settle();
    for (const end = Date.now() + 20_000; Date.now() < end && !page.all('#one-airport').length;) await settle();
  }
  return line;
}

/** The call of the page for one of them. */
export const answerOf = ({ approaches }: ApproachCase) => (): Promise<ApproachesView> =>
  (approaches === 'reading' ? new Promise(() => {}) : 'refused' in approaches ? Promise.reject(new Error(approaches.refused)) : Promise.resolve(structuredClone(approaches)));

/** What the core gives the page of a question. */
const pageWith = (answer: Answer, page: unknown, asked?: Asked) => (async () => structuredClone({ answer, page, ...(asked && { asked }) })) as unknown as InsightsCalls['answerPage'];

/** The page on Approach in depth, by its address, or by its press on Flights. */
export async function openApproaches(one: ApproachCase, options: Parameters<typeof openLogbook>[2] = {}, byPress = false) {
  const { insights } = one, answer = insights.answers.answers.find((a) => a.id === 'stable')!;
  if (!byPress) window.history.replaceState(null, '', `/?p=logbook&tab=Insights&q=stable${one.asked ? `&range=${one.asked.range}&split=${one.asked.split!.by}` : ''}`);
  const line = await openLogbook({ told: load('vatsim-cruise'), insights, history: historyAt() }, null, { approaches: answerOf(one), answerPage: pageWith(answer, one.page, one.asked), seen: async () => ({ id: 'stable', type: null, at: insights.now }), ...options }, !byPress), { page } = line;
  if (byPress) page.click(page.button('Approach in depth'));
  // Its code comes when it is first shown.
  for (const end = Date.now() + 20_000; Date.now() < end && !page.all('#approach').length;) await settle();
  await settle();
  return line;
}

/** The page on the start of descent, by its question on Insights. */
export async function openDescent({ insights, page: given }: DescentCase, options: Parameters<typeof openLogbook>[2] = {}) {
  const line = await openAnswer({ insights, id: 'descent', page: 'there' }, { answerPage: pageWith(insights.answers.answers.find((a) => a.id === 'descent')!, given), ...options }, answerParts.filter((e) => e.id === 'descent')), { page } = line;
  // Its code comes when it is first shown.
  for (const end = Date.now() + 20_000; Date.now() < end && !page.all('[data-v="ans.goes"]').length;) await settle();
  await settle();
  return line;
}

/** Another flight put beside the open one, from the list. */
export async function chooseBeside(page: Page, id: string) {
  page.click(page.find('.wl-select-box[data-press="fl.beside.pick"]'));
  await settle();
  page.click(document.querySelector<HTMLElement>(`[role="option"][id$="-${id}"]`)!);
  for (let i = 0; i < 4; i++) await settle();
}

/** The page of a flight, by its address: the Logbook opens on it. */
export async function openFlight(one: FlightCase, options: Parameters<typeof openLogbook>[2] = {}) {
  window.history.replaceState(null, '', `/?p=logbook&tab=Flights&flight=${one.id}`);
  const line = await openLogbook({ told: load('vatsim-cruise'), insights: one.insights, history: historyAt() }, null, { ...flightCalls(one), ...options }, true), { page } = line;
  for (const end = Date.now() + 20_000; Date.now() < end && !page.all('#flight').length;) await settle();
  await settle();
  if (one.atBeside && one.other && typeof one.page === 'object' && 'beside' in one.page && [...one.page.beside.sameRoute, ...one.page.beside.sameLanding][0].id !== one.other.id) await chooseBeside(page, one.other.id);
  await pressTop(page, 'fl', one.pressed);
  return line;
}

/** What the core answers when the page asks for the flights of the case. */
export const setCalls = ({ view }: SetCase) => ({
  flightSet: (): Promise<FlightSetView> => (view === 'reading' ? new Promise(() => {}) : view === 'unknown' ? Promise.reject(unknownSet()) : 'refused' in view ? Promise.reject(new Error(view.refused)) : Promise.resolve(structuredClone(view))),
});
/** The page of a set of flights, by its address. */
export async function openSet(one: SetCase, options: Parameters<typeof openLogbook>[2] = {}) {
  window.history.replaceState(null, '', `/?p=logbook&tab=Flights&set=${encodeURIComponent(one.set)}`);
  const line = await openLogbook({ told: load('vatsim-cruise'), insights: one.insights, history: historyAt() }, null, { ...setCalls(one), ...options }, true), { page } = line;
  for (const end = Date.now() + 20_000; Date.now() < end && !page.all('#set').length;) await settle();
  await settle();
  return line;
}

/** The Logbook on Evenings. */
export const openEvenings = (insights: Insights, options: Parameters<typeof openLogbook>[2] = {}) => openLogbook({ told: load('vatsim-cruise'), insights, history: historyAt() }, 'Evenings', options);
