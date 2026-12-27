// The Logbook's flights and history for the check of the maps, on the PC and on a phone. Each other tab names its own scenes in a file beside this one.
import type { Scene } from '../coverage.ts';
import { document } from '../dom.ts';
import { openLogbook } from '../logbook.ts';
import { historyAt, logbookViews, twenty, type LogbookView } from '../logbookViews.ts';
import { loadInsights } from '../snapshots.ts';

function many(): LogbookView {
  const insights = loadInsights('imported');
  insights.imported!.rows = Array.from({ length: 60 }, () => insights.imported!.rows[0]);
  return { ...logbookViews.imported(), insights };
}
/** More flights than are shown at first. */
const flights = (): LogbookView => { const view = logbookViews.none(), insights = twenty({ imported: null }); return { ...view, insights: { ...insights, flights: 60, logbook: Array.from({ length: 60 }, (_, i) => ({ ...insights.logbook[i % 20], id: `f${i}` })) } }; };
export default async function logbook(): Promise<Scene[]> {
  const scenes: Scene[] = [], views: Record<string, () => LogbookView> = { ...logbookViews, many, flights, 'without an ID': () => ({ ...logbookViews.none(), insights: twenty({ imported: null }), history: historyAt({ hasId: false }) }) };
  for (const place of ['pc', 'device'] as const) for (const [name, view] of Object.entries(views)) {
    const { page, end } = await openLogbook(view(), null, { lock: { here: place } }), add = (what: string, e: Element | null) => { if (e) scenes.push({ name: `the Logbook, ${name}${what}, on ${place}`, place, markup: e.outerHTML }); };
    add('', page.app);
    if (name === 'asking') { page.click(page.button('Remove the imported history')); add(', the question', document.querySelector('.wl-dialog')); }
    end();
  }
  return scenes;
}
