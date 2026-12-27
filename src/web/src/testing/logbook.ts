// The new Logbook under jsdom, open on one of its tabs. For the tests of its tabs, the scenes and the check of the maps.
import { act, source, type Options } from './dom.ts';
import { openLine, tick } from './line.ts';
import { airports, type LogbookView } from './logbookViews.ts';

// A press that opens a flight waits for the code of the debrief: here it is there already.
await source('/src/pages/debrief/DebriefPage.tsx');
const { airportNames } = await source('/src/airports.ts') as typeof import('../airports.ts');

export const settle = async () => { await tick(); await act(async () => { await new Promise((ok) => setTimeout(ok, 0)); }); };
type More = NonNullable<Parameters<typeof openLine>[1]>;

/** `tab`: its name, as "You"; the Logbook opens on Flights. */
export async function openLogbook({ told, insights, history }: LogbookView, tab: string | null = null, options: More & Partial<Options> = {}, addressed = false) {
  airports.forEach((a) => airportNames.put(a));
  const read = () => (insights === 'reading' ? new Promise<never>(() => {}) : 'refused' in insights ? Promise.reject(new Error(insights.refused)) : Promise.resolve(structuredClone(insights)));
  const line = await openLine(told, { insights: read, history: async () => structuredClone(history), ...options }), { page } = line;
  // By an address it is open already.
  if (!addressed) page.click(page.button('Logbook'));
  // The code of the page and of the part come one after the other: a section whose code is still coming is an empty place. A page under a tab may have one for good.
  const drawn = async () => { for (const end = Date.now() + 20_000; Date.now() < end && (!page.all('[role="tabpanel"] > *').length || (!addressed && page.all('.wl-page-logbook > :empty').length));) await settle(); await settle(); };
  await drawn();
  const go = async (name: string) => { page.click(page.all('[role="tab"]').find((t) => t.textContent === name)!); await settle(); await drawn(); };
  if (tab) await go(tab);
  return { ...line, go, main: () => page.text('.wl-app-shell__page') };
}
