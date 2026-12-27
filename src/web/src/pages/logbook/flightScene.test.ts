// The gallery's scene of a flight is the page: its data are the page's words, and both draw the same.
//   UPDATE_SCENES=1 node --test src/pages/logbook/flightScene.test.ts      writes the data anew; then renew the pictures (npm run test:gallery)
import assert from 'node:assert/strict';
import { readFileSync, writeFileSync } from 'node:fs';
import { after, test } from 'node:test';
import { act, close, createElement, createRoot, document, source, window } from '../../testing/dom.ts';
import { flightViews, goneError, type FlightCase } from '../../testing/flightViews.ts';
import { openFlight } from '../../testing/openBook.ts';

after(close);
const flight = await source('/src/stage/insights/flight.ts') as typeof import('../../stage/insights/flight.ts');
const besides = await source('/src/stage/insights/beside.ts') as typeof import('../../stage/insights/beside.ts');
const { stripWords } = await source('/src/stage/insights/last.ts') as typeof import('../../stage/insights/last.ts');
const { slipWords } = await source('/src/stage/insights/slip.ts') as typeof import('../../stage/insights/slip.ts');
const { readingWords } = await source('/src/reading.ts') as typeof import('../../reading.ts');
const { skylineOf } = await source('/src/ui/lib/skyline.ts') as typeof import('../../ui/lib/skyline.ts');
const city = (code: string | null) => code && skylineOf(code).replace('sky-', '');

function drawnOf({ insights: view, id, page, debrief: d, other, atBeside }: FlightCase) {
  const from = { back: flight.backTo({ tab: 'logbook' }) };
  if (page === 'reading') return { ...from, head: flight.flightHead(view, id), reading: readingWords('logbook') };
  if (page === 'gone' || 'refused' in page) return { ...from, head: flight.flightHead(view, id), ...(page === 'gone' ? { none: goneError().message } : { unread: page.refused }) };
  const { ends, slip, strip, ...last } = flight.flightHero(page, d, view);
  return {
    ...from, head: last.head, before: !!page.before, after: !!page.after, last: { ...last, strip: strip && { ...stripWords, ...strip }, slip: slip && { ...slipWords, ...slip, cities: { from: city(ends.from), to: city(ends.to) } } },
    told: flight.toldRows(page), score: flight.scoreOf(page, d), runway: flight.runwayOf(page, view), gaps: flight.gapsOf(page), real: flight.realOf(page), how: flight.howFlight(page, view), choices: besides.choicesOf(page),
    ...(atBeside && { atBeside }), ...(other && { chosen: other.id, beside: other.page === 'reading' ? 'reading' : 'refused' in other.page ? { unread: other.page.refused } : besides.besideOf(page, other.page) }),
  };
}

test('the scene has the data of the page, and draws what the page draws', async () => {
  Object.assign(globalThis, { ResizeObserver: class { observe() {} unobserve() {} disconnect() {} } });
  const file = new URL('../../../../../design-system/line/scenes/insights-flight.json', import.meta.url);
  const now = JSON.parse(JSON.stringify({ words: flight.words, besideWords: besides.besideWords, runwayWords: flight.runwayWords, drawn: Object.fromEntries(Object.entries(flightViews).map(([name, view]) => [name, drawnOf(view())])) }));
  if (process.env.UPDATE_SCENES) writeFileSync(file, `${JSON.stringify(now, null, 1)}\n`);
  assert.deepEqual(JSON.parse(readFileSync(file, 'utf8')), now, 'write it anew with UPDATE_SCENES=1');
  const { default: Scene } = await source('/src/ui/gallery/scenes/insights-flight.tsx');
  const drawn = () => document.querySelector('.wl-page-logbook__part')!.outerHTML.replace(/(id="|url\(#|(labelledby|describedby|controls)=")[^")]*/g, '$1').split(/(?=<)/);
  for (const [name, view] of Object.entries(flightViews)) {
    const { end } = await openFlight(view()), shown = drawn();
    end();
    window.history.replaceState(null, '', '/');
    document.body.innerHTML = '';
    const root = createRoot(document.body.appendChild(document.createElement('div')));
    act(() => root.render(createElement(Scene, { view: name })));
    // The first of what differs, not all of it: a drawing is long.
    const here = drawn(), at = here.findIndex((part, i) => part !== shown[i]);
    assert.deepEqual([here[at], here.length], [shown[at], shown.length], name);
    act(() => root.unmount());
  }
});
