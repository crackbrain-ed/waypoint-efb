// The Logbook under jsdom, open on the tabs that have more than a press: what they are drawn from stands in the files of their views, which need no page.
import type { ApproachesView, Insights } from '../state.ts';
import type { AircraftView } from './aircraftViews.ts';
import { directory, type AirportsCase } from './airportsViews.ts';
import type { ApproachCase } from './approachViews.ts';
import { act, source, window } from './dom.ts';
import { flightCalls, type FlightCase } from './flightViews.ts';
import { openLogbook, settle } from './logbook.ts';
import { historyAt } from './logbookViews.ts';
import { load } from './snapshots.ts';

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

/** The page on Approach in depth, by its press on Flights; of one flight, which has none there, by its address. */
export async function openApproaches(one: ApproachCase, options: Parameters<typeof openLogbook>[2] = {}) {
  const alone = one.insights.logbook.length < 2;
  if (alone) window.history.replaceState(null, '', '/?p=logbook&tab=Insights&q=stable');
  const line = await openLogbook({ told: load('vatsim-cruise'), insights: one.insights, history: historyAt() }, null, { approaches: answerOf(one), ...options }, alone), { page } = line;
  if (!alone) page.click(page.button('Approach in depth'));
  // Its code comes when it is first shown.
  for (const end = Date.now() + 20_000; Date.now() < end && !page.all('#approach').length;) await settle();
  await settle();
  return line;
}

/** The page of a flight, by its address: the Logbook opens on it. */
export async function openFlight(one: FlightCase, options: Parameters<typeof openLogbook>[2] = {}) {
  window.history.replaceState(null, '', `/?p=logbook&tab=Flights&flight=${one.id}`);
  const line = await openLogbook({ told: load('vatsim-cruise'), insights: one.insights, history: historyAt() }, null, { ...flightCalls(one), ...options }, true), { page } = line;
  for (const end = Date.now() + 20_000; Date.now() < end && !page.all('#flight').length;) await settle();
  await settle();
  return line;
}

/** The Logbook on Evenings. */
export const openEvenings = (insights: Insights, options: Parameters<typeof openLogbook>[2] = {}) => openLogbook({ told: load('vatsim-cruise'), insights, history: historyAt() }, 'Evenings', options);
