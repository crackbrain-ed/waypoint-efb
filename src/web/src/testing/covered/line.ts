// The page of a flight at its stages, a page on its way, and what lies over the page.
import type { Snapshot } from '../../state.ts';
import type { Scene } from '../coverage.ts';
import { openWaiting } from '../line.ts';
import { lineScenes } from '../lineScenes.ts';
import { load } from '../snapshots.ts';
import { stageViews } from '../stageViews.ts';
import { answers, file } from '../wire.ts';

function noReport(s: Snapshot): Snapshot { s.flight!.weather = null; return s; }
const flights = (): [string, unknown][] => [
  ...answers().live.filter(([n]) => /(cruise|vatsim-(taxi-out|climb|descent|approach|taxi-in))\.json$/.test(n)), ['a cruise off its route', stageViews.cruise.offroute()[0]],
  ['at the stand', stageViews.stages.stand()[0]], ['at the stand without a report', noReport(stageViews.stages.stand()[0])], ['a landing with its G', stageViews.stages.taxiIn()[0]], ['a wrong altimeter', stageViews.stages.altimeter()[0]],
];

export default async function line(): Promise<Scene[]> {
  const scenes = await lineScenes(flights());
  // The places and the sim, while a page is on its way.
  for (const place of ['pc', 'device'] as const) {
    const { page, end } = await openWaiting(load('vatsim-cruise'), 'flight', { lock: { here: place } });
    scenes.push({ name: `a page on its way on ${place}`, place, markup: page.find('.wl-page-around__nav').outerHTML });
    end();
  }
  // What lies over the page: the data of its gallery scenes, which their tests hold to the page (pages/around/Dialogs.test.ts, aroundTablet.test.ts).
  for (const [name, place] of [['around', 'pc'], ['around-tablet', 'device']] as const) {
    for (const [view, shown] of Object.entries(JSON.parse(file(`design-system/line/scenes/${name}.json`)) as object)) {
      scenes.push({ name: `${name}, ${view}`, place, markup: JSON.stringify(shown).replace(/"(data-(?:v|press|act))":/g, '$1=').replace(/"press":/g, 'data-press=') });
    }
  }
  return scenes;
}
